using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public class BreedingPredictionPanel : MonoBehaviour
{
    [Header("共用介面")]

    [Tooltip("整個白板操作面板，初始請在 Hierarchy 關閉。")]
    public GameObject panelRoot;

    [Tooltip("操作標題。")]
    public TMP_Text titleText;

    [Tooltip("目前步驟的說明文字。")]
    public TMP_Text instructionText;

    [Tooltip("兩個步驟共用的回饋文字，放在步驟面板外。")]
    public TMP_Text feedbackText;

    [Tooltip("關閉面板的按鈕。")]
    public Button closeButton;


    [Header("第一步：親代可提供的因子")]

    [Tooltip("第一步的面板。")]
    public GameObject parentFactorsPage;

    [Tooltip("親代甲可能提供 T。不要指定 Toggle Group。")]
    public Toggle firstParentTToggle;

    [Tooltip("親代甲可能提供 t。不要指定 Toggle Group。")]
    public Toggle firstParentSmallTToggle;

    [Tooltip("親代乙可能提供 T。不要指定 Toggle Group。")]
    public Toggle secondParentTToggle;

    [Tooltip("親代乙可能提供 t。不要指定 Toggle Group。")]
    public Toggle secondParentSmallTToggle;

    [Tooltip("確認雙方可提供因子的按鈕。")]
    public Button confirmFactorsButton;


    [Header("第二步：可能配對")]

    [Tooltip("第二步的面板。")]
    public GameObject combinationPage;

    [Tooltip("甲方下拉選單，依序為請選擇、T、t。")]
    public TMP_Dropdown firstFactorDropdown;

    [Tooltip("乙方下拉選單，依序為請選擇、T、t。")]
    public TMP_Dropdown secondFactorDropdown;

    [Tooltip("加入本次選取配對的按鈕。")]
    public Button addCombinationButton;

    [Tooltip("顯示已加入的配對路徑與雙方來源。")]
    public TMP_Text combinationListText;

    [Tooltip("確認配對清單的按鈕。")]
    public Button confirmCombinationsButton;


    // 本次遊戲的操作紀錄；關閉面板不清除。
    private bool factorsConfirmed;
    private bool combinationsConfirmed;

    // 0=甲T乙T、1=甲T乙t、2=甲t乙T、3=甲t乙t。
    // 保留加入順序；Tt 與 tT 是不同的來源路徑。
    private readonly List<int> combinations = new List<int>();

    private bool initialized;
    private bool isOpen;

    private Action onCompleted;
    private Action onClosed;


    public void Start()
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(false);
        }
    }

    public bool Open(
        bool narrative,
        Action completedCallback,
        Action closedCallback)
    {
        if (!IsConfigured())
        {
            Debug.LogError("白板操作面板尚未設定完整。", this);
            return false;
        }

        if (isOpen)
            return false;

        InitializeButtons();

        onCompleted = completedCallback;
        onClosed = closedCallback;
        isOpen = true;

        titleText.text = narrative
            ? "育種預測草稿"
            : "子代可能組合";

        feedbackText.text = "";

        panelRoot.SetActive(true);
        RefreshPanel();

        return true;
    }


    private bool IsConfigured()
    {
        return panelRoot != null &&
               titleText != null &&
               instructionText != null &&
               feedbackText != null &&
               closeButton != null &&
               parentFactorsPage != null &&
               firstParentTToggle != null &&
               firstParentSmallTToggle != null &&
               secondParentTToggle != null &&
               secondParentSmallTToggle != null &&
               confirmFactorsButton != null &&
               combinationPage != null &&
               firstFactorDropdown != null &&
               secondFactorDropdown != null &&
               addCombinationButton != null &&
               combinationListText != null &&
               confirmCombinationsButton != null;
    }


    private void InitializeButtons()
    {
        if (initialized)
            return;

        // 程式綁定，Inspector 不要重複設定 On Click。
        confirmFactorsButton.onClick.AddListener(ConfirmFactors);
        addCombinationButton.onClick.AddListener(AddCombination);
        confirmCombinationsButton.onClick.AddListener(
            ConfirmCombinations
        );
        closeButton.onClick.AddListener(Close);

        initialized = true;
    }


    private void ConfirmFactors()
    {
        if (!isOpen || factorsConfirmed)
            return;

        bool correct =
            firstParentTToggle.isOn &&
            firstParentSmallTToggle.isOn &&
            secondParentTToggle.isOn &&
            secondParentSmallTToggle.isOn;

        if (!correct)
        {
            feedbackText.text =
                "再看看雙方的 Tt：形成生殖細胞時，" +
                "這一對會分開，各自可能提供哪個因子？";
            return;
        }

        factorsConfirmed = true;

        feedbackText.text =
            "雙方都可能提供 T 或 t；每次受精時，雙方各提供一個。";

        RefreshPanel();
    }


    private void AddCombination()
    {
        if (!isOpen || !factorsConfirmed || combinationsConfirmed)
            return;

        int first = firstFactorDropdown.value;
        int second = secondFactorDropdown.value;

        if (first < 1 || first > 2 ||
            second < 1 || second > 2)
        {
            feedbackText.text = "請先選擇甲方與乙方各提供的因子。";
            return;
        }

        int key = (first - 1) * 2 + (second - 1);

        if (combinations.Contains(key))
        {
            feedbackText.text = "這條配對已經記錄，請試試其他配對。";
            return;
        }

        combinations.Add(key);

        // 新增一筆後清空選擇，方便進行下一次配對。
        firstFactorDropdown.SetValueWithoutNotify(0);
        secondFactorDropdown.SetValueWithoutNotify(0);

        feedbackText.text = "已加入配對。";

        RefreshPanel();
    }


    private void ConfirmCombinations()
    {
        if (!isOpen || !factorsConfirmed || combinationsConfirmed)
            return;

        if (combinations.Count != 4)
        {
            feedbackText.text =
                "還有可能的配對未列出，請檢查雙方的 T、t 是否都配對過。";
            return;
        }

        // 先鎖定完成狀態，避免重複通知任務。
        combinationsConfirmed = true;
        RefreshPanel();

        feedbackText.text =
            "配對清單已完成，沒有漏列或重複的來源路徑。";

        onCompleted?.Invoke();
    }


    private void RefreshPanel()
    {
        parentFactorsPage.SetActive(!factorsConfirmed);
        combinationPage.SetActive(factorsConfirmed);

        instructionText.text = !factorsConfirmed
            ? "親代甲與親代乙的因子組合都是 Tt。\n" +
              "請分別勾選各方可能提供的因子；可複選，每次只提供其中一個。"
            : combinationsConfirmed
                ? "已完成配對清單，可關閉白板。"
                : "每次從甲、乙各選一個因子，加入一條可能配對。\n" +
                  "請保留雙方來源，檢查是否有漏列或重複。";

        firstFactorDropdown.interactable = !combinationsConfirmed;
        secondFactorDropdown.interactable = !combinationsConfirmed;
        addCombinationButton.interactable = !combinationsConfirmed;
        confirmCombinationsButton.interactable =
            !combinationsConfirmed;

        if (combinations.Count == 0)
        {
            combinationListText.text = "尚未加入配對";
            return;
        }

        List<string> lines = new List<string>();

        for (int i = 0; i < combinations.Count; i++)
        {
            int key = combinations[i];

            string first = key / 2 == 0 ? "T" : "t";
            string second = key % 2 == 0 ? "T" : "t";

            lines.Add(
                $"{i + 1}. 甲提供 {first} ＋ 乙提供 {second}" +
                $" → {first}{second}"
            );
        }

        combinationListText.text = string.Join("\n", lines);
    }


    public void Close()
    {
        if (!isOpen)
            return;

        isOpen = false;

        Action callback = onClosed;
        onClosed = null;
        onCompleted = null;

        panelRoot.SetActive(false);

        callback?.Invoke();
    }


    private void OnDestroy()
    {
        if (!initialized)
            return;

        if (confirmFactorsButton != null)
            confirmFactorsButton.onClick.RemoveListener(ConfirmFactors);

        if (addCombinationButton != null)
            addCombinationButton.onClick.RemoveListener(AddCombination);

        if (confirmCombinationsButton != null)
            confirmCombinationsButton.onClick.RemoveListener(
                ConfirmCombinations
            );

        if (closeButton != null)
            closeButton.onClick.RemoveListener(Close);
    }
}