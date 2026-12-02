using UnityEngine;

// 只負責白板距離判斷，不管理 A、B 任務。
public class PredictionBoardInteractable : MonoBehaviour
{
    [Tooltip("玩家可操作白板的水平距離。")]
    [Min(0.1f)]
    public float interactionDistance = 2.5f;

    public bool IsPlayerInRange(Transform player)
    {
        if (player == null)
            return false;

        InteractionDebug.LogDistance(
            "操作白板",
            player,
            transform,
            interactionDistance
        );

        Vector3 difference = player.position - transform.position;
        difference.y = 0f;

        return difference.sqrMagnitude <=
               interactionDistance * interactionDistance;
    }
}