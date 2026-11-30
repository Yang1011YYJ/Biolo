using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEditor.SceneManagement;

public class AssetUsageChecker : EditorWindow
{
    [SerializeField]
    private List<SceneAsset> scenes = new List<SceneAsset>();

    [SerializeField]
    private DefaultAsset sourceFolder;

    [SerializeField]
    private List<UnityEngine.Object> extraAssets =
        new List<UnityEngine.Object>();

    private readonly List<string> usedAssets = new List<string>();
    private readonly List<string> candidateAssets = new List<string>();

    private Vector2 scrollPosition;
    private bool showUsed;
    private bool showCandidates = true;
    private bool hasScanned;

    [MenuItem("Tools/素材管理/素材使用檢查")]
    public static void OpenWindow()
    {
        GetWindow<AssetUsageChecker>("素材使用檢查");
    }

    private void OnGUI()
    {
        scrollPosition = EditorGUILayout.BeginScrollView(scrollPosition);

        EditorGUILayout.LabelField(
            "素材使用檢查",
            EditorStyles.boldLabel
        );

        EditorGUILayout.HelpBox(
            "先儲存場景與 Prefab，再執行掃描。\n" +
            "「未找到引用」是待確認清單，不代表一定可以排除。",
            MessageType.Info
        );

        EditorGUILayout.Space();

        DrawSceneInputs();

        EditorGUILayout.Space();

        sourceFolder = (DefaultAsset)EditorGUILayout.ObjectField(
            new GUIContent(
                "要檢查的素材資料夾",
                "拖入第三方素材資料夾，一次檢查一個。"
            ),
            sourceFolder,
            typeof(DefaultAsset),
            false
        );

        EditorGUILayout.Space();

        DrawExtraAssetInputs();

        EditorGUILayout.Space();

        if (GUILayout.Button("開始掃描", GUILayout.Height(32)))
        {
            Scan();
        }

        if (hasScanned)
        {
            EditorGUILayout.Space();

            if (GUILayout.Button(
                "封存未引用素材（保留原資料夾結構）",
                GUILayout.Height(32)))
            {
                ArchiveCandidates();

                // 封存後清單已改變，下一次重繪再更新介面。
                GUIUtility.ExitGUI();
            }

            EditorGUILayout.LabelField(
                $"找到引用：{usedAssets.Count} 個｜" +
                $"未找到引用：{candidateAssets.Count} 個",
                EditorStyles.boldLabel
            );

            EditorGUILayout.HelpBox(
                "程式以字串路徑載入的資源、Addressables、" +
                "Resources、StreamingAssets，以及外掛工具使用的資源，" +
                "需要額外確認或加入保留清單。\n" +
                "停用中的場景物件若仍有引用，也會列為保留。",
                MessageType.Warning
            );

            DrawResults(
                ref showUsed,
                "找到引用，需要保留",
                usedAssets
            );

            DrawResults(
                ref showCandidates,
                "未找到引用，等待確認",
                candidateAssets
            );
        }

        EditorGUILayout.EndScrollView();
    }

    private void DrawSceneInputs()
    {
        EditorGUILayout.LabelField(
            "要保留的場景",
            EditorStyles.boldLabel
        );

        for (int i = 0; i < scenes.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();

            scenes[i] = (SceneAsset)EditorGUILayout.ObjectField(
                $"場景 {i + 1}",
                scenes[i],
                typeof(SceneAsset),
                false
            );

            if (GUILayout.Button("移除", GUILayout.Width(48)))
            {
                scenes.RemoveAt(i);
                i--;
            }

            EditorGUILayout.EndHorizontal();
        }

        if (GUILayout.Button("新增場景欄位"))
        {
            scenes.Add(null);
        }

        if (GUILayout.Button("加入目前開啟且已儲存的場景"))
        {
            for (int i = 0;
                 i < UnityEngine.SceneManagement.SceneManager.sceneCount;
                 i++)
            {
                var scene =
                    UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);

                if (string.IsNullOrEmpty(scene.path))
                    continue;

                SceneAsset asset =
                    AssetDatabase.LoadAssetAtPath<SceneAsset>(scene.path);

                if (asset != null && !scenes.Contains(asset))
                {
                    scenes.Add(asset);
                }
            }
        }
    }

    private void DrawExtraAssetInputs()
    {
        EditorGUILayout.LabelField(
            "額外保留的資源或資料夾",
            EditorStyles.boldLabel
        );

        EditorGUILayout.HelpBox(
            "可拖入道具資料庫、動態生成的 Prefab、" +
            "Resources 或 Addressables 使用的資源。\n" +
            "指定資料夾會保留整個資料夾及其相依資源。",
            MessageType.None
        );

        for (int i = 0; i < extraAssets.Count; i++)
        {
            EditorGUILayout.BeginHorizontal();

            extraAssets[i] = EditorGUILayout.ObjectField(
                $"保留 {i + 1}",
                extraAssets[i],
                typeof(UnityEngine.Object),
                false
            );

            if (GUILayout.Button("移除", GUILayout.Width(48)))
            {
                extraAssets.RemoveAt(i);
                i--;
            }

            EditorGUILayout.EndHorizontal();
        }

        if (GUILayout.Button("新增保留欄位"))
        {
            extraAssets.Add(null);
        }
    }

    private void Scan()
    {
        hasScanned = false;
        usedAssets.Clear();
        candidateAssets.Clear();

        string folderPath = AssetDatabase.GetAssetPath(sourceFolder);

        if (!AssetDatabase.IsValidFolder(folderPath) ||
            !folderPath.StartsWith("Assets/", StringComparison.Ordinal))
        {
            EditorUtility.DisplayDialog(
                "請指定素材資料夾",
                "請拖入 Assets 底下要檢查的第三方素材資料夾。",
                "確定"
            );
            return;
        }

        string[] scenePaths = scenes
            .Where(scene => scene != null)
            .Select(AssetDatabase.GetAssetPath)
            .Distinct()
            .ToArray();

        if (scenePaths.Length == 0)
        {
            EditorUtility.DisplayDialog(
                "尚未指定場景",
                "請至少加入一個要保留的場景。",
                "確定"
            );
            return;
        }

        HashSet<string> roots =
            new HashSet<string>(scenePaths, StringComparer.Ordinal);

        foreach (UnityEngine.Object asset in extraAssets)
        {
            if (asset == null)
                continue;

            string path = AssetDatabase.GetAssetPath(asset);

            if (AssetDatabase.IsValidFolder(path))
            {
                foreach (string guid in AssetDatabase.FindAssets(
                    "",
                    new[] { path }))
                {
                    string childPath =
                        AssetDatabase.GUIDToAssetPath(guid);

                    if (!AssetDatabase.IsValidFolder(childPath))
                        roots.Add(childPath);
                }
            }
            else if (!string.IsNullOrEmpty(path))
            {
                roots.Add(path);
            }
        }

        try
        {
            HashSet<string> dependencies = new HashSet<string>(
                AssetDatabase.GetDependencies(roots.ToArray(), true),
                StringComparer.Ordinal
            );

            string[] paths = AssetDatabase.FindAssets(
                    "",
                    new[] { folderPath })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(path => !AssetDatabase.IsValidFolder(path))
                .Distinct()
                .OrderBy(path => path, StringComparer.Ordinal)
                .ToArray();

            foreach (string path in paths)
            {
                if (dependencies.Contains(path))
                    usedAssets.Add(path);
                else
                    candidateAssets.Add(path);
            }

            hasScanned = true;
        }
        catch (Exception exception)
        {
            Debug.LogException(exception);

            EditorUtility.DisplayDialog(
                "掃描失敗",
                "請查看 Console 的錯誤訊息。",
                "確定"
            );
        }
    }

    private void DrawResults(
        ref bool expanded,
        string title,
        List<string> paths)
    {
        expanded = EditorGUILayout.Foldout(
            expanded,
            $"{title}（{paths.Count}）",
            true
        );

        if (!expanded)
            return;

        foreach (string path in paths)
        {
            EditorGUILayout.BeginHorizontal();

            EditorGUILayout.SelectableLabel(
                path,
                GUILayout.Height(EditorGUIUtility.singleLineHeight)
            );

            if (GUILayout.Button("定位", GUILayout.Width(48)))
            {
                UnityEngine.Object asset =
                    AssetDatabase.LoadMainAssetAtPath(path);

                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }

            EditorGUILayout.EndHorizontal();
        }
    }

    private void ArchiveCandidates()
    {
        const string archiveRoot = "Assets/LocalOnlyAssets";

        string sourcePath = AssetDatabase.GetAssetPath(sourceFolder);

        // 不允許掃描或再次封存封存區。
        if (sourcePath == archiveRoot ||
            sourcePath.StartsWith(
                archiveRoot + "/",
                StringComparison.Ordinal))
        {
            EditorUtility.DisplayDialog(
                "不能封存這個資料夾",
                "請選擇原本的第三方素材資料夾，" +
                "不要選擇 LocalOnlyAssets。",
                "確定"
            );
            return;
        }

        // 先詢問是否儲存場景。
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            return;

        // 使用者如果選擇不儲存，就暫停封存，
        // 避免拿舊場景資料判斷目前正在使用的素材。
        for (int i = 0;
             i < UnityEngine.SceneManagement.SceneManager.sceneCount;
             i++)
        {
            var scene =
                UnityEngine.SceneManagement.SceneManager.GetSceneAt(i);

            if (scene.isDirty ||
                (scene.isLoaded && string.IsNullOrEmpty(scene.path)))
            {
                EditorUtility.DisplayDialog(
                    "請先儲存場景",
                    "所有開啟的場景都必須先儲存，才能封存素材。",
                    "確定"
                );
                return;
            }
        }

        AssetDatabase.SaveAssets();

        // 封存前重新掃描，避免使用過期結果。
        Scan();

        if (!hasScanned)
            return;

        // 程式、編譯設定及 Shader 暫時保留，
        // 這些檔案可能不靠場景引用也會生效。
        HashSet<string> protectedExtensions =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
            ".cs",
            ".dll",
            ".asmdef",
            ".asmref",
            ".rsp",
            ".shader",
            ".shadergraph",
            ".shadersubgraph",
            ".compute",
            ".cginc",
            ".hlsl",
            ".hlslinc",
            ".glslinc"
            };

        List<string> filesToMove = candidateAssets
            .Where(path => !protectedExtensions.Contains(
                System.IO.Path.GetExtension(path)))
            .ToList();

        int skipped = candidateAssets.Count - filesToMove.Count;

        if (filesToMove.Count == 0)
        {
            EditorUtility.DisplayDialog(
                "沒有可封存的素材",
                "目前沒有未引用素材，或候選檔案皆屬於暫時保留的程式與 Shader。",
                "確定"
            );
            return;
        }

        bool confirmed = EditorUtility.DisplayDialog(
            "封存未引用素材",
            $"將移動 {filesToMove.Count} 個檔案到：\n" +
            $"{archiveRoot}\n\n" +
            "保留原資料夾結構，已引用素材維持原位。\n" +
            $"另有 {skipped} 個程式或 Shader 檔案暫時保留。\n\n" +
            "請確認動態載入的資源已加入額外保留清單。\n" +
            "移動後不支援 Ctrl＋Z。",
            "確認封存",
            "取消"
        );

        if (!confirmed)
            return;

        int moved = 0;
        List<string> errors = new List<string>();

        try
        {
            foreach (string source in filesToMove)
            {
                // 例如：
                // Assets/environment/素材包/Prefabs/白板.prefab
                // → Assets/LocalOnlyAssets/environment/素材包/Prefabs/白板.prefab
                string destination =
                    archiveRoot + "/" + source.Substring("Assets/".Length);

                string destinationFolder =
                    System.IO.Path.GetDirectoryName(destination)
                        .Replace('\\', '/');

                EnsureFolderExists(destinationFolder);

                // 避免覆寫以前封存的同名檔案。
                if (!string.IsNullOrEmpty(
                        AssetDatabase.AssetPathToGUID(destination)))
                {
                    errors.Add("目的地已存在，未移動：" + source);
                    continue;
                }

                string error =
                    AssetDatabase.MoveAsset(source, destination);

                if (string.IsNullOrEmpty(error))
                {
                    moved++;
                }
                else
                {
                    errors.Add(source + "\n" + error);
                }
            }
        }
        catch (Exception exception)
        {
            errors.Add(exception.Message);
            Debug.LogException(exception);
        }
        finally
        {
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();

            // 重新顯示留在原素材資料夾的資源。
            Scan();
        }

        foreach (string error in errors)
        {
            Debug.LogWarning("素材封存：" + error);
        }

        EditorUtility.DisplayDialog(
            "封存結果",
            $"已移動：{moved} 個\n" +
            $"暫時保留程式／Shader：{skipped} 個\n" +
            $"失敗或目的地重複：{errors.Count} 個\n\n" +
            "請檢查場景材質、模型及遊戲流程。" +
            "若有失敗，請查看 Console。",
            "確定"
        );
    }

    private void EnsureFolderExists(string folderPath)
    {
        if (AssetDatabase.IsValidFolder(folderPath))
            return;

        string parent =
            System.IO.Path.GetDirectoryName(folderPath)
                .Replace('\\', '/');

        string folderName =
            System.IO.Path.GetFileName(folderPath);

        EnsureFolderExists(parent);

        string guid = AssetDatabase.CreateFolder(parent, folderName);

        if (string.IsNullOrEmpty(guid))
        {
            throw new InvalidOperationException(
                "無法建立封存資料夾：" + folderPath
            );
        }
    }
}