
using UnityEngine;
using UnityEditor;
using System;
using System.Linq;
using System.Collections.Generic;

public class HierarchyBrowser : EditorWindow
{
    [SerializeField] private GameObject root;
    [SerializeField] private GameObject targetCategory;

    private string search = "";
    private string categoryName = "";
    private int sortMode = 0;
    private int filterMode = 0;
    private bool includeChildren = true;
    private bool showParent = true;
    private Vector2 scroll;

    // 儲存勾選的物件
    private HashSet<GameObject> selectedObjects =
        new HashSet<GameObject>();

    private readonly string[] sortOptions =
    {
        "A → Z",
        "Z → A",
        "原始順序"
    };

    private readonly string[] filterOptions =
    {
        "全部物件",
        "啟用中",
        "未啟用",
        "Mesh 物件",
        "具有 Collider",
        "空物件"
    };

    [MenuItem("Tools/Hierarchy Browser")]
    public static void OpenWindow()
    {
        GetWindow<HierarchyBrowser>("Hierarchy Browser");
    }

    private void OnEnable()
    {
        EditorApplication.hierarchyChanged += Repaint;
        Selection.selectionChanged += Repaint;
    }

    private void OnDisable()
    {
        EditorApplication.hierarchyChanged -= Repaint;
        Selection.selectionChanged -= Repaint;
    }

    private void OnGUI()
    {
        EditorGUILayout.LabelField(
            "物件瀏覽器", EditorStyles.boldLabel);

        // ==============================
        // 瀏覽範圍
        // ==============================

        GameObject newRoot =
            (GameObject)EditorGUILayout.ObjectField(
                "Root Object",
                root,
                typeof(GameObject),
                true);

        if (newRoot != root)
        {
            root = newRoot;
            selectedObjects.Clear();
            targetCategory = null;
        }

        if (GUILayout.Button("使用目前選取的物件"))
        {
            root = Selection.activeGameObject;
            selectedObjects.Clear();
            targetCategory = null;
        }

        includeChildren = EditorGUILayout.Toggle(
            "包含所有子物件", includeChildren);

        showParent = EditorGUILayout.Toggle(
            "顯示所屬分類", showParent);

        search = EditorGUILayout.TextField(
            "搜尋名稱", search);

        sortMode = EditorGUILayout.Popup(
            "排序方式", sortMode, sortOptions);

        filterMode = EditorGUILayout.Popup(
            "篩選條件", filterMode, filterOptions);

        if (root == null)
        {
            EditorGUILayout.HelpBox(
                "請指定要瀏覽的父物件。",
                MessageType.Info);
            return;
        }

        selectedObjects.RemoveWhere(obj =>
            obj == null ||
            obj == root ||
            !obj.transform.IsChildOf(root.transform));

        List<GameObject> objects = GetObjects()
            .Where(obj =>
                obj.name.IndexOf(
                    search,
                    StringComparison.OrdinalIgnoreCase
                ) >= 0)
            .Where(PassFilter)
            .ToList();

        if (sortMode == 0)
        {
            objects.Sort((a, b) =>
                EditorUtility.NaturalCompare(
                    a.name, b.name));
        }
        else if (sortMode == 1)
        {
            objects.Sort((a, b) =>
                EditorUtility.NaturalCompare(
                    b.name, a.name));
        }

        // ==============================
        // 批次選取
        // ==============================

        EditorGUILayout.Space();
        EditorGUILayout.BeginHorizontal();

        if (GUILayout.Button("全選搜尋結果"))
        {
            foreach (GameObject obj in objects)
                selectedObjects.Add(obj);
        }

        if (GUILayout.Button("取消全選"))
        {
            selectedObjects.Clear();
        }

        EditorGUILayout.EndHorizontal();

        EditorGUILayout.LabelField(
            $"搜尋結果：{objects.Count}　" +
            $"已勾選：{selectedObjects.Count}");

        // ==============================
        // 物件清單
        // ==============================

        scroll = EditorGUILayout.BeginScrollView(scroll);

        foreach (GameObject obj in objects)
        {
            EditorGUILayout.BeginHorizontal();

            bool isSelected =
                selectedObjects.Contains(obj);

            bool newSelected = GUILayout.Toggle(
                isSelected, "", GUILayout.Width(18));

            if (newSelected != isSelected)
            {
                if (newSelected)
                    selectedObjects.Add(obj);
                else
                    selectedObjects.Remove(obj);
            }

            Color oldColor = GUI.backgroundColor;

            if (Selection.activeGameObject == obj)
                GUI.backgroundColor = Color.cyan;

            string label = obj.name;

            if (showParent &&
                obj.transform.parent != null)
            {
                label += "  [" +
                    obj.transform.parent.name + "]";
            }

            GUIContent content = new GUIContent(
                label,
                AssetPreview.GetMiniThumbnail(obj));

            if (GUILayout.Button(
                content,
                EditorStyles.miniButton,
                GUILayout.Height(24)))
            {
                Selection.activeGameObject = obj;
                EditorGUIUtility.PingObject(obj);
            }

            GUI.backgroundColor = oldColor;

            if (GUILayout.Button(
                "定位",
                GUILayout.Width(42),
                GUILayout.Height(24)))
            {
                Selection.activeGameObject = obj;

                if (SceneView.lastActiveSceneView != null)
                {
                    SceneView.lastActiveSceneView
                        .FrameSelected();
                }
            }

            EditorGUILayout.EndHorizontal();
        }

        EditorGUILayout.EndScrollView();

        // ==============================
        // 分類功能
        // ==============================

        EditorGUILayout.Space();
        EditorGUILayout.LabelField(
            "批次分類", EditorStyles.boldLabel);

        categoryName = EditorGUILayout.TextField(
            "新分類名稱", categoryName);

        using (new EditorGUI.DisabledScope(
            selectedObjects.Count == 0 ||
            string.IsNullOrWhiteSpace(categoryName) ||
            EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("建立分類並移入物件"))
            {
                CreateCategoryAndMove();
            }
        }

        EditorGUILayout.Space();

        targetCategory =
            (GameObject)EditorGUILayout.ObjectField(
                "現有分類",
                targetCategory,
                typeof(GameObject),
                true);

        using (new EditorGUI.DisabledScope(
            targetCategory == null ||
            selectedObjects.Count == 0 ||
            EditorApplication.isPlayingOrWillChangePlaymode))
        {
            if (GUILayout.Button("移入現有分類"))
            {
                MoveToCategory(targetCategory);
            }
        }

        EditorGUILayout.HelpBox(
            "分類會實際改變父子物件關係，" +
            "並嘗試保留世界座標、旋轉及大小。" +
            "可使用 Ctrl + Z 復原。",
            MessageType.Info);
    }

    // ==============================
    // 建立新的分類
    // ==============================

    private void CreateCategoryAndMove()
    {
        if (root == null ||
            EditorUtility.IsPersistent(root) ||
            !root.scene.IsValid() ||
            !root.scene.isLoaded)
        {
            return;
        }

        string newName = categoryName.Trim();

        // 如果同名分類已存在，直接使用
        Transform existing =
            root.transform.Cast<Transform>()
                .FirstOrDefault(t => t.name == newName);

        if (existing != null)
        {
            MoveToCategory(existing.gameObject);
            return;
        }

        List<GameObject> moving = GetMovingObjects();

        if (!ValidateObjects(moving, root))
            return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        Undo.SetCurrentGroupName("建立物件分類");

        GameObject category = new GameObject(newName);

        UnityEngine.SceneManagement.SceneManager
            .MoveGameObjectToScene(category, root.scene);

        Undo.RegisterCreatedObjectUndo(
            category, "建立分類");

        Undo.SetTransformParent(
            category.transform,
            root.transform,
            "設定分類父物件");

        Undo.RecordObject(
            category.transform, "重設分類 Transform");

        category.transform.localPosition = Vector3.zero;
        category.transform.localRotation = Quaternion.identity;
        category.transform.localScale = Vector3.one;

        MoveObjects(moving, category);

        Undo.CollapseUndoOperations(group);

        targetCategory = category;
        categoryName = "";
        selectedObjects.Clear();

        Selection.activeGameObject = category;
        Repaint();
        GUIUtility.ExitGUI();
    }

    // ==============================
    // 移入現有分類
    // ==============================

    private void MoveToCategory(GameObject category)
    {
        if (category == null)
            return;

        List<GameObject> moving = GetMovingObjects();

        if (!ValidateObjects(moving, category))
            return;

        Undo.IncrementCurrentGroup();
        int group = Undo.GetCurrentGroup();

        Undo.SetCurrentGroupName("批次移動物件");

        MoveObjects(moving, category);

        Undo.CollapseUndoOperations(group);

        selectedObjects.Clear();
        Selection.activeGameObject = category;

        Repaint();
        GUIUtility.ExitGUI();
    }

    private void MoveObjects(
        List<GameObject> moving,
        GameObject category)
    {
        foreach (GameObject obj in moving)
        {
            if (obj.transform.parent == category.transform)
                continue;

            Undo.SetTransformParent(
                obj.transform,
                category.transform,
                "移動物件至分類");
        }
    }

    // 避免同時移動父物件及其子物件，
    // 破壞原本的階層關係
    private List<GameObject> GetMovingObjects()
    {
        return selectedObjects
            .Where(obj => obj != null)
            .Where(obj => !selectedObjects.Any(parent =>
                parent != null &&
                parent != obj &&
                obj.transform.IsChildOf(parent.transform)))
            .ToList();
    }

    // ==============================
    // 安全性檢查
    // ==============================

    private bool ValidateObjects(
        List<GameObject> moving,
        GameObject category)
    {
        if (moving.Count == 0)
            return false;

        if (EditorUtility.IsPersistent(category) ||
            !category.scene.IsValid() ||
            !category.scene.isLoaded ||
            (category != root &&
             !category.transform.IsChildOf(root.transform)))
        {
            EditorUtility.DisplayDialog(
                "無法分類",
                "分類必須是目前 Root 範圍內的場景物件。",
                "確定");
            return false;
        }

        if (PrefabUtility.IsPartOfPrefabInstance(category) ||
            category.transform is RectTransform)
        {
            EditorUtility.DisplayDialog(
                "無法分類",
                "請使用一般場景中的 3D 空物件作為分類，" +
                "避免修改 Prefab 或 UI 結構。",
                "確定");
            return false;
        }

        foreach (GameObject obj in moving)
        {
            if (obj == category ||
                category.transform.IsChildOf(obj.transform) ||
                obj.scene != category.scene)
            {
                EditorUtility.DisplayDialog(
                    "無法分類",
                    "分類位置不合法，可能造成循環階層或跨場景移動。",
                    "確定");
                return false;
            }

            // 避免修改 UI 階層
            if (obj.transform is RectTransform)
            {
                EditorUtility.DisplayDialog(
                    "無法分類",
                    obj.name + " 屬於 UI 物件。",
                    "確定");
                return false;
            }

            // 允許移動完整 Prefab，以及額外新增的物件
            // 但禁止直接拆散 Prefab 原有的內部結構
            if (PrefabUtility.IsPartOfPrefabInstance(obj) &&
                !PrefabUtility.IsOutermostPrefabInstanceRoot(obj) &&
                !PrefabUtility.IsAddedGameObjectOverride(obj))
            {
                EditorUtility.DisplayDialog(
                    "無法分類",
                    obj.name + " 是 Prefab 的內部子物件。" +
                    "\n請選擇完整的 Prefab 根物件。",
                    "確定");
                return false;
            }
        }

        return true;
    }

    // ==============================
    // 取得物件
    // ==============================

    private List<GameObject> GetObjects()
    {
        List<GameObject> result =
            new List<GameObject>();

        if (includeChildren)
        {
            Transform[] children =
                root.GetComponentsInChildren<Transform>(
                    true);

            foreach (Transform child in children)
            {
                if (child != root.transform)
                    result.Add(child.gameObject);
            }
        }
        else
        {
            foreach (Transform child in root.transform)
            {
                result.Add(child.gameObject);
            }
        }

        return result;
    }

    // ==============================
    // 篩選物件
    // ==============================

    private bool PassFilter(GameObject obj)
    {
        switch (filterMode)
        {
            case 1:
                return obj.activeInHierarchy;

            case 2:
                return !obj.activeInHierarchy;

            case 3:
                return obj.GetComponent<MeshFilter>() != null
                    || obj.GetComponent<SkinnedMeshRenderer>() != null;

            case 4:
                return obj.GetComponent<Collider>() != null;

            case 5:
                return obj.GetComponents<Component>()
                    .All(c => c is Transform);

            default:
                return true;
        }
    }
}
