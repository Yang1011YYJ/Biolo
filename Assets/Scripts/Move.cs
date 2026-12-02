using UnityEngine; // 引入 Unity 基本功能。
using UnityEngine.AI; // 引入 NavMesh 導航功能。

public class Move : MonoBehaviour
{
    [Tooltip("移動途中持續低速多久，才檢查角色是否真的卡住。")][Min(0.05f)]public float blockedAnimationDelay = 0.25f;
    private Vector3 lastWalkCheckPosition;
    private float lastWalkCheckTime;

    // ==========================================
    // NavMesh
    // ==========================================

    [Header("NavMesh")]
    public NavMeshAgent agent;
    // 控制玩家在 NavMesh 上移動。

    [Header("NavMesh 邊界設定")]
    // 遇到 NavMesh 邊界時，除了 Agent 自己的 Radius 之外，// 再額外往 NavMesh 內側退多少距離。
    [Tooltip("遇到nav邊界額外內縮多少距離")] public float edgeStopPadding = 0.05f;
    // 新目的地與上一個實際目的地至少相差多少，才重新呼叫 SetDestination。
    //避免長按時一直對同一個邊界點重新尋路。
    [Tooltip("新目的地與上一個實際目的地至少相差多少，才重新呼叫 SetDestination。")] public float destinationUpdateThreshold = 0.15f;

    // ==========================================
    // 角色動畫
    // ==========================================

    [Header("角色動畫")]
    public Animator animator;
    [Tooltip("水平速度低於此值時，再確認角色實際移動了多少。")][Min(0.001f)] public float walkSpeedThreshold = 0.05f;
    // 實際速度低於這個值時，
    // 視為已經停止。
    [Tooltip("方向相差幾度以上，才停下來播轉身動畫。")][Range(1f, 180f)]public float turnAnimationAngle = 60f;
    [Tooltip("原地轉身每秒旋轉幾度。數值越小，轉得越慢。")][Min(1f)]public float turnSpeed = 240f;
    [Tooltip("明顯轉彎時，前進速度最多保留直走速度的多少。")][Range(0.1f, 1f)]public float cornerSpeedRatio = 0.4f;
    private float straightWalkSpeed;
    private bool isTurning;
    private Quaternion turnTargetRotation;
    private bool previousAgentUpdateRotation;
    private bool waitingForDirection;


    // ==========================================
    // 移動設定
    // ==========================================

    [Header("移動設定")]
    [Tooltip("玩家目前是否允許移動。")] public bool canMove = true;
    // 玩家目前是否允許移動。
    [Tooltip("判斷是否到達目的地時，額外允許的距離誤差。")]public float arrivalTolerance = 0.05f;
    // 判斷是否到達目的地時，額外允許的距離誤差。


    // ==========================================
    // 目前路徑資料
    // ==========================================

    private NavMeshPath calculatedPath;
    // 暫存路徑計算結果。
    private Vector3 actualDestination;
    // 玩家目前真正要走到的 NavMesh 位置。
    private bool hasDestination = false;
    // 目前是否有正在前往的目的地。

    // ==========================================
    // 上一次真正目的地
    // ==========================================

    private Vector3 lastActualDestination;
    // 上一次真正交給 Agent 的目的地。
    private bool hasLastActualDestination = false;
    // 是否曾經設定過真正目的地。

    // ==========================================
    // 初始化
    // ==========================================

    private void Awake()
    {
        // 如果 Inspector 沒有指定 Agent。
        if (agent == null)
        {
            // 自動取得 Player 上的 NavMeshAgent。
            agent = GetComponent<NavMeshAgent>();
        }


        // 如果 Inspector 沒有指定 Animator。
        if (animator == null)
        {
            // 從 Player 或子物件尋找 Animator。
            animator = GetComponentInChildren<Animator>();
        }


        // 建立可重複使用的 NavMeshPath。
        calculatedPath = new NavMeshPath();

        if (agent != null)
            straightWalkSpeed = agent.speed;
    }

    private void Update()
    {
        if (agent == null || !agent.isActiveAndEnabled || !agent.isOnNavMesh ||
            !canMove)
        {
            if (isTurning || hasDestination)
                StopMoving();

            return;
        }

        // 先處理轉身。即使只是站在原地面向白板，沒有目的地，也能轉完。
        if (isTurning)
        {
            UpdateTurn();
            return;
        }

        if (!hasDestination || agent.pathPending)
            return;

        if (!agent.hasPath || agent.remainingDistance <= agent.stoppingDistance)
        {
            StopMoving();
            return;
        }

        if (waitingForDirection)
        {
            ChooseMovementDirection();
            return;
        }

        if (agent.isStopped)
        {
            SetWalking(false);
            return;
        }

        UpdateCornerSpeed();
        UpdateWalkingAnimation();
    }
    private void UpdateCornerSpeed()
    {
        Vector3 direction = agent.steeringTarget - agent.nextPosition;
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f)
            return;

        Vector3 forward = agent.transform.forward;
        forward.y = 0f;

        float angle = Vector3.Angle(forward, direction);

        // 小於 10 度維持直走速度，到 60 度時降到轉彎速度。
        float bend = Mathf.InverseLerp(10f, 60f, angle);
        float targetSpeed = straightWalkSpeed *
                            Mathf.Lerp(1f, cornerSpeedRatio, bend);

        // 入彎立即降低上限，出彎再平順恢復。
        if (targetSpeed < agent.speed)
        {
            agent.speed = targetSpeed;
        }
        else
        {
            agent.speed = Mathf.MoveTowards(
                agent.speed,
                targetSpeed,
                straightWalkSpeed * 2f * Time.deltaTime
            );
        }
    }
    private void ChooseMovementDirection()
    {
        waitingForDirection = false;

        // 看路徑的下一個轉折點，角色遇到桌子或牆時會朝繞路方向起步。
        Vector3 direction = agent.steeringTarget - agent.nextPosition;

        BeginTurn(direction, true);

        // 小角度時 BeginTurn 會直接返回，這時就能立刻往前走。
        if (!isTurning)
            ResumeWalking();
    }

    // ==========================================
    // 開始或恢復直走
    // ==========================================
    private void ResumeWalking()
    {
        waitingForDirection = false;
        agent.isStopped = false;

        // 剛轉完身時速度接近零，從這裡重新開始計算卡住時間。
        lastWalkCheckPosition = agent.transform.position;
        lastWalkCheckTime = Time.time;

        SetWalking(true);
    }

    // ==========================================
    // 設定玩家目的地
    // ==========================================

    // ==========================================
    // 設定玩家目的地
    // ==========================================

    public void SetTargetPosition(
        Vector3 requestedPosition)
    {
        // ======================================
        // 基本安全檢查
        // ======================================

        // 如果目前不允許玩家移動。
        if (!canMove)
        {
            return;
        }


        // 如果沒有 NavMeshAgent。
        if (agent == null)
        {
            return;
        }


        // 如果 Agent 沒有啟用。
        if (!agent.enabled)
        {
            return;
        }


        // 如果 Agent 目前不在 NavMesh 上。
        if (!agent.isOnNavMesh)
        {
            return;
        }


        // ======================================
        // 重新計算路徑
        // ======================================

        // 清除上一次計算結果。
        calculatedPath.ClearCorners();


        // 計算玩家目前位置到點擊位置的路徑。
        bool foundPath =
            agent.CalculatePath(
                requestedPosition,
                calculatedPath
            );

        // 顯示這次實際使用的路徑狀態。
        Debug.Log(
            $"尋路結果：{foundPath}｜狀態：{calculatedPath.status}｜" +
            $"玩家：{agent.transform.position}｜點擊：{requestedPosition}"
        );

        // 在 Scene 視窗畫出計算後的路徑，持續顯示 5 秒。
        Vector3[] debugCorners = calculatedPath.corners;

        for (int i = 1; i < debugCorners.Length; i++)
        {
            Debug.DrawLine(
                debugCorners[i - 1] + Vector3.up * 0.2f,
                debugCorners[i] + Vector3.up * 0.2f,
                Color.red,
                5f
            );
        }

        // 如果完全找不到任何路徑。
        // 原始點擊位置無法尋路時，
        // 沿著點擊位置往玩家方向，尋找可抵達的位置。
        if (!foundPath ||
            calculatedPath.status == NavMeshPathStatus.PathInvalid)
        {
            TryMoveCloserAlongLine(requestedPosition);
            return;
        }


        // ======================================
        // 完整路徑
        // ======================================

        if (
            calculatedPath.status ==
            NavMeshPathStatus.PathComplete
        )
        {
            // 代表這個位置真的可以抵達。
            //
            // 直接讓 NavMeshAgent 自己尋路。
            // 有牆壁、轉角時也會自己繞過去。
            TrySetActualDestination(
                requestedPosition
            );


            return;
        }


        // ======================================
        // 部分路徑
        // ======================================

        if (
            calculatedPath.status ==
            NavMeshPathStatus.PathPartial
        )
        {
            // 取得這條 Partial Path 的所有轉折點。
            Vector3[] corners =
                calculatedPath.corners;


            // 完全沒有 corner 就不移動。
            if (corners.Length == 0)
            {
                return;
            }


            // ==================================
            // 找到 NavMesh 邊界位置
            // ==================================

            // Partial Path 最後一個 corner
            // 就是目前能走到的最遠位置。
            Vector3 edgePosition =
                corners[corners.Length - 1];


            // ==================================
            // 計算進入邊界的方向
            // ==================================

            Vector3 pathDirection;


            // 如果至少有兩個 corner。
            if (corners.Length >= 2)
            {
                // 使用最後一段路徑的方向。
                pathDirection =
                    edgePosition -
                    corners[corners.Length - 2];
            }
            else
            {
                // 如果只有一個 corner，
                // 就使用玩家目前位置到邊界的方向。
                pathDirection =
                    edgePosition -
                    transform.position;
            }


            // 不考慮高度。
            pathDirection.y = 0f;


            // 如果方向有效。
            if (pathDirection.sqrMagnitude > 0.001f)
            {
                // 正規化方向。
                pathDirection.Normalize();
            }


            // ==================================
            // 往 NavMesh 內側退一小段
            // ==================================

            // Agent 的 Radius 代表角色在導航時
            // 本身需要占用的水平空間。
            //
            // 如果直接停在 polygon 最外緣，
            // 模型或 Agent 很容易看起來跨出 Bake。
            float safeDistance =
                agent.radius +
                edgeStopPadding;


            // 從真正的 NavMesh 邊界，
            // 沿著路徑反方向退回去。
            Vector3 safeEdgePosition =
                edgePosition -
                pathDirection *
                safeDistance;

            Debug.Log(
                $"有執行內縮｜邊界：{edgePosition}｜" +
                $"內縮目的地：{safeEdgePosition}｜內縮距離：{safeDistance}"
            );

            // 將安全位置設成真正目的地。
            TrySetActualDestination(
                safeEdgePosition
            );


            return;
        }


        // ======================================
        // 無效路徑
        // ======================================

        // PathInvalid 時完全不移動。
        return;
    }

    // ==========================================
    // 系統指定移動：只接受完整路徑
    // ==========================================

    public bool TrySetSystemTargetPosition(Vector3 destination)
    {
        if (!canMove ||
            agent == null ||
            !agent.enabled ||
            !agent.isOnNavMesh)
        {
            return false;
        }

        // 不使用定位空物件的高度。
        destination.y = agent.transform.position.y;

        calculatedPath.ClearCorners();

        if (!agent.CalculatePath(destination, calculatedPath) ||
            calculatedPath.status != NavMeshPathStatus.PathComplete)
        {
            return false;
        }

        Vector3[] corners = calculatedPath.corners;

        if (corners.Length == 0)
        {
            return false;
        }

        // 避免目標離 NavMesh 太遠，
        // Unity 對應到附近其他位置卻被當成成功。
        Vector3 pathEnd = corners[corners.Length - 1];

        if (GetPlanarSqrDistance(pathEnd, destination) > 0.15f * 0.15f)
        {
            return false;
        }

        agent.isStopped = false;

        // 直接使用剛剛驗證過的路徑。
        if (!agent.SetPath(calculatedPath))
        {
            return false;
        }

        actualDestination = pathEnd;
        lastActualDestination = pathEnd;
        hasLastActualDestination = true;
        hasDestination = true;

        OnMovementAccepted();

        return true;
    }

    // ==========================================
    // 嘗試移動到完整可達路徑
    // ==========================================

    private bool TryMoveToCompletePath(
        Vector3 destination)
    {
        // 清除之前的路徑資料。
        calculatedPath.ClearCorners();


        // 計算前往這個位置的路徑。
        bool foundPath =
            agent.CalculatePath(
                destination,
                calculatedPath
            );


        // 如果連路徑都沒有找到。
        if (!foundPath)
        {
            return false;
        }


        // 只有完整路徑才接受。
        if (
            calculatedPath.status !=
            NavMeshPathStatus.PathComplete
        )
        {
            return false;
        }


        // 設定真正目的地。
        return TrySetActualDestination(destination);
    }


    // ==========================================
    // 真正設定 NavMeshAgent 的目的地
    // ==========================================

    private bool TrySetActualDestination(Vector3 newDestination)
    {
        float stopDistance = agent.stoppingDistance;

        // 點在角色腳下或停止範圍內，直接停下。
        if (GetPlanarSqrDistance(agent.nextPosition, newDestination)
            <= stopDistance * stopDistance)
        {
            StopMoving();
            return false;
        }

        // 只有正在前往相近目標時，才略過重複的移動指令。
        if (hasDestination && hasLastActualDestination &&
            GetPlanarSqrDistance(newDestination, lastActualDestination)
            <= destinationUpdateThreshold * destinationUpdateThreshold)
        {
            return true;
        }

        if (!agent.SetDestination(newDestination))
            return false;

        agent.isStopped = false;
        actualDestination = newDestination;
        lastActualDestination = newDestination;
        hasLastActualDestination = true;
        hasDestination = true;

        OnMovementAccepted();
        return true;
    }

    // ==========================================
    // 計算 XZ 平面的距離平方
    // ==========================================

    private float GetPlanarSqrDistance(
        Vector3 pointA,
        Vector3 pointB)
    {
        // 計算兩點差距。
        Vector3 difference =
            pointA -
            pointB;


        // 不計算高度差。
        difference.y = 0f;


        // 回傳平方距離。
        return difference.sqrMagnitude;
    }


    // ==========================================
    // 開啟／關閉玩家移動
    // ==========================================

    public void SetMovementEnabled(
        bool enabled)
    {
        // 更新玩家移動權限。
        canMove =
            enabled;


        // Agent 不存在。
        if (agent == null)
        {
            return;
        }


        // Agent 沒啟用。
        if (!agent.enabled)
        {
            return;
        }


        // Agent 不在 NavMesh。
        if (!agent.isOnNavMesh)
        {
            SetWalking(false);
            return;
        }


        // 禁止玩家移動。
        if (!enabled)
        {
            StopMoving();
        }
        else
        {
            // 重新允許 Agent。
            agent.isStopped =
                false;
        }
    }


    // ==========================================
    // 立即停止玩家
    // ==========================================

    public void StopMoving()
    {
        waitingForDirection = false;
        hasDestination = false;
        hasLastActualDestination = false;

        SetWalking(false);
        EndTurn();

        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh)
        {
            agent.isStopped = true;
            agent.ResetPath();
            agent.speed = straightWalkSpeed;
        }
    }


    // ==========================================
    // 更新 Walk / Idle
    // ==========================================

    private void SetWalking(
        bool isWalking)
    {
        // Animator 不存在。
        if (animator == null)
        {
            return;
        }


        // 更新 Animator 中的 walk Bool。
        animator.SetBool(
            "walk",
            isWalking
        );
    }

    // ==========================================
    // 沿玩家與點擊位置的直線，尋找可達目的地
    // ==========================================

    private bool TryMoveCloserAlongLine(Vector3 requestedPosition)
    {
        Vector3 startPosition = agent.nextPosition;

        float planarDistance = Mathf.Sqrt(
            GetPlanarSqrDistance(startPosition, requestedPosition)
        );

        if (planarDistance <= 0.01f)
        {
            return false;
        }

        // 一般每隔約 0.1 單位檢查一次。
        // 遠距離時最多檢查 256 段，限制單次搜尋成本。
        const float searchStep = 0.1f;
        const int maxSegments = 256;

        int segments = Mathf.Clamp(
            Mathf.CeilToInt(planarDistance / searchStep),
            1,
            maxSegments
        );

        // 只搜尋候選點附近的小範圍 NavMesh。
        const float sampleRadius = 0.3f;

        // 使用與玩家相同的 Agent 類型及可行走區域。
        NavMeshQueryFilter filter = new NavMeshQueryFilter
        {
            agentTypeID = agent.agentTypeID,
            areaMask = agent.areaMask
        };

        // 從點擊位置開始，逐步退向玩家。
        for (int i = segments; i >= 1; i--)
        {
            float t = (float)i / segments;

            Vector3 candidatePosition = Vector3.Lerp(
                startPosition,
                requestedPosition,
                t
            );

            // 先將候選位置對應到附近的 NavMesh。
            if (!NavMesh.SamplePosition(
                    candidatePosition,
                    out NavMeshHit hit,
                    sampleRadius,
                    filter))
            {
                continue;
            }

            // 限制水平偏移，避免搜尋點明顯偏離原本直線。
            if (GetPlanarSqrDistance(
                    candidatePosition,
                    hit.position) > searchStep * searchStep)
            {
                continue;
            }

            // 避免選到玩家腳下，造成幾乎沒有移動。
            float minimumMoveDistance =
                agent.stoppingDistance + arrivalTolerance;

            if (GetPlanarSqrDistance(
                    startPosition,
                    hit.position) <=
                minimumMoveDistance * minimumMoveDistance)
            {
                continue;
            }

            // 找到 NavMesh 不代表玩家一定走得到。
            // 必須再確認完整路徑。
            if (!TryMoveToCompletePath(hit.position))
            {
                continue;
            }

            Debug.DrawLine(
                startPosition + Vector3.up * 0.2f,
                hit.position + Vector3.up * 0.2f,
                Color.green,
                2f
            );

            Debug.Log(
                $"改走直線上的可達位置｜" +
                $"原始點擊：{requestedPosition}｜" +
                $"替代目的地：{hit.position}"
            );

            return true;
        }

        // 沒有找到可向前移動的替代位置。
        return false;
    }

    // 成功接受目的地後呼叫。
    // 長按更新同一段移動時，不反覆重設起步保護。
    private void OnMovementAccepted()
    {
        // 有效目的地已經成立，當下就給走路意圖。
        // 短距離點擊也不用等速度上升。
        SetWalking(true);

        // 先保留路徑、暫停前進，決定要直接走還是先轉身。
        agent.isStopped = true;
        waitingForDirection = true;

        // 若正在轉身，先轉完，再依最新一次點擊決定方向。
        if (isTurning || agent.pathPending || !agent.hasPath)
            return;

        ChooseMovementDirection();
    }

    private void UpdateWalkingAnimation()
    {
        Vector3 position = agent.transform.position;
        Vector3 velocity = agent.velocity;
        velocity.y = 0f;

        float threshold = Mathf.Max(0.001f, walkSpeedThreshold);

        // 正常移動，或障礙移開後恢復移動。
        if (velocity.sqrMagnitude > threshold * threshold)
        {
            lastWalkCheckPosition = position;
            lastWalkCheckTime = Time.time;
            SetWalking(true);
            return;
        }

        // 剛起步的瞬間速度也可能很低，先給角色時間移動。
        float elapsed = Time.time - lastWalkCheckTime;
        if (elapsed < blockedAnimationDelay)
            return;

        // 持續低速之後，再看這段時間實際走了多遠。
        float minimumTravel = threshold * elapsed;
        float actualTravelSqr =
            GetPlanarSqrDistance(position, lastWalkCheckPosition);

        SetWalking(actualTravelSqr > minimumTravel * minimumTravel);

        lastWalkCheckPosition = position;
        lastWalkCheckTime = Time.time;
    }

    private void BeginTurn(Vector3 direction, bool walkAfterTurn)
    {
        direction.y = 0f;
        if (direction.sqrMagnitude < 0.0001f || animator == null)
            return;

        Transform body = agent.transform;
        float angle = Vector3.SignedAngle(body.forward, direction, Vector3.up);
        float absoluteAngle = Mathf.Abs(angle);

        turnTargetRotation = Quaternion.LookRotation(direction, Vector3.up);

        // 行走中的小轉角交給 NavMeshAgent。
        // 如果只是要站著面向某個物件，小角度也允許轉。
        if (!isTurning && walkAfterTurn && absoluteAngle < turnAnimationAngle)
            return;

        if (!isTurning)
            previousAgentUpdateRotation = agent.updateRotation;

        isTurning = true;
        agent.isStopped = true;
        agent.updateRotation = false;
        agent.speed = straightWalkSpeed * cornerSpeedRatio;

        // walk 表示「轉完還要不要繼續走」。
        SetWalking(walkAfterTurn);

        bool turnBack = absoluteAngle >= 150f;
        animator.SetBool("turn180", turnBack);
        animator.SetBool("turnLeft", !turnBack && angle < 0f);
        animator.SetBool("turnRight", !turnBack && angle >= 0f);
    }

    private void UpdateTurn()
    {
        Transform body = agent.transform;

        body.rotation = Quaternion.RotateTowards(
            body.rotation,
            turnTargetRotation,
            turnSpeed * Time.deltaTime
        );

        float remainingAngle =
    Quaternion.Angle(body.rotation, turnTargetRotation);

        // 身體已經大致朝向路徑，才讓角色用轉彎速度邁出去。
        // 如果途中又點了新位置，先等新方向確認。
        if (remainingAngle <= 25f &&
            hasDestination &&
            !waitingForDirection &&
            !agent.pathPending &&
            agent.hasPath)
        {
            agent.isStopped = false;
        }

        if (remainingAngle > 0.5f)
            return;

        body.rotation = turnTargetRotation;

        bool continueWalking = canMove && hasDestination;
        SetWalking(continueWalking);
        EndTurn();

        // 只要求面向物件，轉完留在 Idle。
        if (!continueWalking)
        {
            agent.isStopped = true;
            return;
        }

        // 轉到一半又點了別處，先確認新路徑，避免往舊方向滑一步。
        if (waitingForDirection)
            return;

        // 回到走路，同時重新開始計算「卡住多久」。
        ResumeWalking();
    }

    private void EndTurn()
    {
        if (!isTurning)
            return;

        isTurning = false;

        if (agent != null)
            agent.updateRotation = previousAgentUpdateRotation;

        if (animator != null)
        {
            animator.SetBool("turnLeft", false);
            animator.SetBool("turnRight", false);
            animator.SetBool("turn180", false);
        }
    }

    public void FaceTarget(Transform target)
    {
        if (target == null || agent == null || !agent.isActiveAndEnabled ||
            !agent.isOnNavMesh || !canMove)
            return;

        StopMoving();

        Vector3 direction = target.position - agent.transform.position;
        BeginTurn(direction, false);
    }
}