#if UNITY_EDITOR
using TMPro;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;

public static class ChatUISetupEditor
{
    private const string CanvasName = "SharedChatCanvas";

    [MenuItem("Tools/Chat UI/Tạo Khung Chat (Shared Mode)")]
    public static void CreateSharedChatUI()
    {
        EnsureEventSystem();

        // Kiểm tra xem scene đã có SharedChatCanvas chưa để tránh tạo trùng
        GameObject existing = GameObject.Find(CanvasName);
        if (existing != null)
        {
            Selection.activeGameObject = existing;
            EditorUtility.DisplayDialog(
                "Khung Chat đã tồn tại",
                $"Scene hiện tại đã có '{CanvasName}'. Đã chọn sẵn trong Hierarchy.",
                "OK");
            return;
        }

        // 1. Canvas gốc
        GameObject canvasObj = new GameObject(CanvasName, typeof(RectTransform));
        Undo.RegisterCreatedObjectUndo(canvasObj, "Create Shared Chat UI");

        Canvas canvas = canvasObj.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 50;

        UnityEngine.UI.CanvasScaler scaler = canvasObj.AddComponent<UnityEngine.UI.CanvasScaler>();
        scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasObj.AddComponent<UnityEngine.UI.GraphicRaycaster>();

        // 2. ChatPanel (góc dưới bên trái)
        GameObject chatPanel = CreateUIObject("ChatPanel", canvasObj.transform);
        RectTransform panelRect = chatPanel.GetComponent<RectTransform>();
        panelRect.anchorMin = new Vector2(0f, 0f);
        panelRect.anchorMax = new Vector2(0f, 0f);
        panelRect.pivot = new Vector2(0f, 0f);
        panelRect.anchoredPosition = new Vector2(20f, 20f);
        panelRect.sizeDelta = new Vector2(420f, 320f);

        UnityEngine.UI.Image panelBg = chatPanel.AddComponent<UnityEngine.UI.Image>();
        panelBg.color = new Color(0.07f, 0.09f, 0.14f, 0.88f);
        panelBg.raycastTarget = true;

        UnityEngine.UI.VerticalLayoutGroup panelLayout = chatPanel.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        panelLayout.padding = new RectOffset(10, 10, 8, 10);
        panelLayout.spacing = 8f;
        panelLayout.childControlWidth = true;
        panelLayout.childControlHeight = true;
        panelLayout.childForceExpandWidth = true;
        panelLayout.childForceExpandHeight = false;

        UnityEngine.UI.ContentSizeFitter panelFitter = chatPanel.AddComponent<UnityEngine.UI.ContentSizeFitter>();
        panelFitter.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.Unconstrained;
        panelFitter.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

        // 3. Header
        GameObject header = CreateUIObject("Header", chatPanel.transform);
        UnityEngine.UI.LayoutElement headerLayoutElement = header.AddComponent<UnityEngine.UI.LayoutElement>();
        headerLayoutElement.preferredHeight = 36f;

        UnityEngine.UI.Image headerBg = header.AddComponent<UnityEngine.UI.Image>();
        headerBg.color = new Color(0.11f, 0.15f, 0.23f, 0.95f);
        headerBg.raycastTarget = false;

        UnityEngine.UI.HorizontalLayoutGroup headerLayout = header.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        headerLayout.padding = new RectOffset(10, 8, 4, 4);
        headerLayout.spacing = 8f;
        headerLayout.childAlignment = TextAnchor.MiddleLeft;
        headerLayout.childControlWidth = true;
        headerLayout.childControlHeight = true;
        headerLayout.childForceExpandWidth = false;
        headerLayout.childForceExpandHeight = true;

        GameObject titleObj = CreateUIObject("TitleText", header.transform);
        UnityEngine.UI.LayoutElement titleLE = titleObj.AddComponent<UnityEngine.UI.LayoutElement>();
        titleLE.flexibleWidth = 1f;
        TextMeshProUGUI titleText = CreateTMPText(titleObj, "CHAT PHÒNG", 16f, FontStyles.Bold, new Color(0.95f, 0.97f, 1f, 1f), TextAlignmentOptions.MidlineLeft);

        GameObject statusObj = CreateUIObject("StatusText", header.transform);
        UnityEngine.UI.LayoutElement statusLE = statusObj.AddComponent<UnityEngine.UI.LayoutElement>();
        statusLE.preferredWidth = 90f;
        TextMeshProUGUI statusText = CreateTMPText(statusObj, "Online: 1", 13f, FontStyles.Normal, new Color(0.29f, 0.87f, 0.5f, 1f), TextAlignmentOptions.MidlineRight);

        GameObject toggleBtnObj = CreateUIObject("ToggleButton", header.transform);
        UnityEngine.UI.LayoutElement toggleLE = toggleBtnObj.AddComponent<UnityEngine.UI.LayoutElement>();
        toggleLE.preferredWidth = 28f;
        toggleLE.preferredHeight = 26f;

        UnityEngine.UI.Image toggleImg = toggleBtnObj.AddComponent<UnityEngine.UI.Image>();
        toggleImg.color = new Color(0.2f, 0.26f, 0.36f, 1f);
        UnityEngine.UI.Button toggleButton = toggleBtnObj.AddComponent<UnityEngine.UI.Button>();
        toggleButton.targetGraphic = toggleImg;

        GameObject toggleTextObj = CreateUIObject("Label", toggleBtnObj.transform);
        StretchFull(toggleTextObj.GetComponent<RectTransform>());
        TextMeshProUGUI toggleButtonText = CreateTMPText(toggleTextObj, "-", 18f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);

        // 4. BodyContainer (chứa ScrollView + InputBar để có thể thu gọn khi nhấn nút -)
        GameObject bodyContainer = CreateUIObject("BodyContainer", chatPanel.transform);
        UnityEngine.UI.LayoutElement bodyLE = bodyContainer.AddComponent<UnityEngine.UI.LayoutElement>();
        bodyLE.preferredHeight = 260f;

        UnityEngine.UI.VerticalLayoutGroup bodyLayout = bodyContainer.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        bodyLayout.spacing = 8f;
        bodyLayout.childControlWidth = true;
        bodyLayout.childControlHeight = true;
        bodyLayout.childForceExpandWidth = true;
        bodyLayout.childForceExpandHeight = false;

        // 5. ScrollView (đúng chuẩn ScrollRect -> Viewport [Mask+Image] -> Content [VLG+CSF])
        GameObject scrollViewObj = CreateUIObject("MessageScrollView", bodyContainer.transform);
        UnityEngine.UI.LayoutElement scrollLE = scrollViewObj.AddComponent<UnityEngine.UI.LayoutElement>();
        scrollLE.flexibleHeight = 1f;
        scrollLE.minHeight = 180f;

        UnityEngine.UI.Image scrollBg = scrollViewObj.AddComponent<UnityEngine.UI.Image>();
        scrollBg.color = new Color(0.04f, 0.06f, 0.1f, 0.78f);

        UnityEngine.UI.ScrollRect scrollRect = scrollViewObj.AddComponent<UnityEngine.UI.ScrollRect>();
        scrollRect.horizontal = false;
        scrollRect.vertical = true;
        scrollRect.movementType = UnityEngine.UI.ScrollRect.MovementType.Clamped;
        scrollRect.scrollSensitivity = 25f;

        GameObject viewportObj = CreateUIObject("Viewport", scrollViewObj.transform);
        RectTransform viewportRect = viewportObj.GetComponent<RectTransform>();
        StretchFull(viewportRect);
        UnityEngine.UI.Image viewportImg = viewportObj.AddComponent<UnityEngine.UI.Image>();
        viewportImg.color = Color.white;
        UnityEngine.UI.Mask viewportMask = viewportObj.AddComponent<UnityEngine.UI.Mask>();
        viewportMask.showMaskGraphic = false;

        GameObject contentObj = CreateUIObject("Content", viewportObj.transform);
        RectTransform contentRect = contentObj.GetComponent<RectTransform>();
        contentRect.anchorMin = new Vector2(0f, 1f);
        contentRect.anchorMax = new Vector2(1f, 1f);
        contentRect.pivot = new Vector2(0.5f, 1f);
        contentRect.anchoredPosition = Vector2.zero;
        contentRect.sizeDelta = new Vector2(0f, 0f);

        UnityEngine.UI.VerticalLayoutGroup contentLayout = contentObj.AddComponent<UnityEngine.UI.VerticalLayoutGroup>();
        contentLayout.padding = new RectOffset(8, 8, 6, 6);
        contentLayout.spacing = 4f;
        contentLayout.childAlignment = TextAnchor.UpperLeft;
        contentLayout.childControlWidth = true;
        contentLayout.childControlHeight = true;
        contentLayout.childForceExpandWidth = true;
        contentLayout.childForceExpandHeight = false;

        UnityEngine.UI.ContentSizeFitter contentFitter = contentObj.AddComponent<UnityEngine.UI.ContentSizeFitter>();
        contentFitter.horizontalFit = UnityEngine.UI.ContentSizeFitter.FitMode.Unconstrained;
        contentFitter.verticalFit = UnityEngine.UI.ContentSizeFitter.FitMode.PreferredSize;

        scrollRect.viewport = viewportRect;
        scrollRect.content = contentRect;

        // 6. InputBar (Ô nhập + Nút Gửi)
        GameObject inputBar = CreateUIObject("InputBar", bodyContainer.transform);
        UnityEngine.UI.LayoutElement inputBarLE = inputBar.AddComponent<UnityEngine.UI.LayoutElement>();
        inputBarLE.preferredHeight = 40f;

        UnityEngine.UI.HorizontalLayoutGroup inputBarLayout = inputBar.AddComponent<UnityEngine.UI.HorizontalLayoutGroup>();
        inputBarLayout.spacing = 8f;
        inputBarLayout.childControlWidth = true;
        inputBarLayout.childControlHeight = true;
        inputBarLayout.childForceExpandWidth = false;
        inputBarLayout.childForceExpandHeight = true;

        // 6a. TMP_InputField
        GameObject inputObj = CreateUIObject("MessageInput", inputBar.transform);
        UnityEngine.UI.LayoutElement inputLE = inputObj.AddComponent<UnityEngine.UI.LayoutElement>();
        inputLE.flexibleWidth = 1f;

        UnityEngine.UI.Image inputBg = inputObj.AddComponent<UnityEngine.UI.Image>();
        inputBg.color = new Color(0.13f, 0.17f, 0.25f, 1f);

        TMP_InputField inputField = inputObj.AddComponent<TMP_InputField>();
        inputField.targetGraphic = inputBg;

        GameObject textAreaObj = CreateUIObject("Text Area", inputObj.transform);
        RectTransform textAreaRect = textAreaObj.GetComponent<RectTransform>();
        StretchFull(textAreaRect, 10f, 10f, 6f, 6f);
        textAreaObj.AddComponent<UnityEngine.UI.RectMask2D>();

        GameObject placeholderObj = CreateUIObject("Placeholder", textAreaObj.transform);
        StretchFull(placeholderObj.GetComponent<RectTransform>());
        TextMeshProUGUI placeholderText = CreateTMPText(
            placeholderObj,
            "Nhập tin nhắn... (Enter để gửi)",
            14f,
            FontStyles.Italic,
            new Color(0.58f, 0.64f, 0.72f, 0.85f),
            TextAlignmentOptions.MidlineLeft);

        GameObject inputTextObj = CreateUIObject("Text", textAreaObj.transform);
        StretchFull(inputTextObj.GetComponent<RectTransform>());
        TextMeshProUGUI inputText = CreateTMPText(
            inputTextObj,
            string.Empty,
            14f,
            FontStyles.Normal,
            Color.white,
            TextAlignmentOptions.MidlineLeft);

        inputField.textViewport = textAreaRect;
        inputField.textComponent = inputText;
        inputField.placeholder = placeholderText;
        inputField.fontAsset = inputText.font;
        inputField.pointSize = 14f;
        inputField.lineType = TMP_InputField.LineType.SingleLine;
        inputField.characterLimit = 200;

        // 6b. Nút Gửi
        GameObject sendBtnObj = CreateUIObject("SendButton", inputBar.transform);
        UnityEngine.UI.LayoutElement sendLE = sendBtnObj.AddComponent<UnityEngine.UI.LayoutElement>();
        sendLE.preferredWidth = 76f;

        UnityEngine.UI.Image sendImg = sendBtnObj.AddComponent<UnityEngine.UI.Image>();
        sendImg.color = new Color(0.15f, 0.39f, 0.92f, 1f);

        UnityEngine.UI.Button sendButton = sendBtnObj.AddComponent<UnityEngine.UI.Button>();
        sendButton.targetGraphic = sendImg;

        GameObject sendLabelObj = CreateUIObject("Label", sendBtnObj.transform);
        StretchFull(sendLabelObj.GetComponent<RectTransform>());
        CreateTMPText(sendLabelObj, "Gửi", 15f, FontStyles.Bold, Color.white, TextAlignmentOptions.Center);

        // 7. Gắn SharedChatManager và nối toàn bộ tham chiếu
        SharedChatManager chatManager = canvasObj.AddComponent<SharedChatManager>();
        SerializedObject serializedManager = new SerializedObject(chatManager);
        serializedManager.FindProperty("chatRoot").objectReferenceValue = chatPanel;
        serializedManager.FindProperty("bodyContainer").objectReferenceValue = bodyContainer;
        serializedManager.FindProperty("scrollRect").objectReferenceValue = scrollRect;
        serializedManager.FindProperty("messageContent").objectReferenceValue = contentObj.transform;
        serializedManager.FindProperty("messageInput").objectReferenceValue = inputField;
        serializedManager.FindProperty("sendButton").objectReferenceValue = sendButton;
        serializedManager.FindProperty("toggleButton").objectReferenceValue = toggleButton;
        serializedManager.FindProperty("toggleButtonText").objectReferenceValue = toggleButtonText;
        serializedManager.FindProperty("statusText").objectReferenceValue = statusText;
        serializedManager.ApplyModifiedPropertiesWithoutUndo();

        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        Selection.activeGameObject = chatPanel;

        Debug.Log("[ChatUISetupEditor] Đã tạo khung Chat Shared Mode thành công! Nhấn Play -> Start Shared Client để sử dụng.");
    }

    private static void EnsureEventSystem()
    {
        if (Object.FindFirstObjectByType<EventSystem>() != null) return;

        GameObject eventSystemObj = new GameObject("EventSystem");
        Undo.RegisterCreatedObjectUndo(eventSystemObj, "Create EventSystem");
        eventSystemObj.AddComponent<EventSystem>();

#if ENABLE_INPUT_SYSTEM
        eventSystemObj.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        eventSystemObj.AddComponent<StandaloneInputModule>();
#endif
    }

    private static GameObject CreateUIObject(string name, Transform parent)
    {
        GameObject obj = new GameObject(name, typeof(RectTransform));
        obj.transform.SetParent(parent, false);
        return obj;
    }

    private static void StretchFull(RectTransform rect, float left = 0f, float right = 0f, float top = 0f, float bottom = 0f)
    {
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(left, bottom);
        rect.offsetMax = new Vector2(-right, -top);
    }

    private static TextMeshProUGUI CreateTMPText(
        GameObject target,
        string content,
        float fontSize,
        FontStyles style,
        Color color,
        TextAlignmentOptions alignment)
    {
        TextMeshProUGUI tmp = target.AddComponent<TextMeshProUGUI>();
        tmp.text = content;
        tmp.fontSize = fontSize;
        tmp.fontStyle = style;
        tmp.color = color;
        tmp.alignment = alignment;
        tmp.raycastTarget = false;
        if (TMP_Settings.defaultFontAsset != null)
        {
            tmp.font = TMP_Settings.defaultFontAsset;
        }
        return tmp;
    }
}
#endif
