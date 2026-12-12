using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Thirteenth step: recovery code. The name card gets a "Recovery code" button that opens a card
// where the player makes a code, or types one from another phone to get that player back.
public static partial class UIRedesign
{
    private const string RecoveryMarker = "Recovery";

    [MenuItem("AR Tetris/Apply Recovery Code UI")]
    public static void RunRecoveryUI()
    {
        ConfigureSprites();
        rounded = LoadSprite("ui_rounded");
        neon = LoadSprite("ui_neon");
        neonLine = LoadSprite("ui_neon_line");
        TMP_FontAsset pixel = EnsurePixelFont();
        Material callout = EnsurePixelCallout(pixel);
        rankingFont = pixel;

        foreach (bool isAR in new[] { false, true })
        {
            SceneEditing.Edit(isAR ? GameScenes.AR : GameScenes.GamePlay, scene =>
            {
                Transform ui = FindRoot(scene, "UI");
                Transform popup = ui.Find("Popup");
                Transform nameCard = popup.Find(NameMarker);

                RecoveryMenu card = BuildRecoveryCard(popup, nameCard, pixel);
                RecoveryButton(nameCard, card);

                ApplyPixelFont(ui, pixel, callout, FindInScene<GameFeedback>(scene));
                AddMotion(ui, popup);
                if (Get<PopupAnimator>(card.transform) == null)
                    card.gameObject.AddComponent<PopupAnimator>();
            });
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Redesign] Recovery code UI done.");
    }

    public static bool IsRecoveryUINeeded()
    {
        return AnySceneLacks(RecoveryMarker);
    }

    // The name card grows at the bottom to make room for the button.
    private static void RecoveryButton(Transform nameCard, RecoveryMenu card)
    {
        NeonCard(nameCard, new Vector2(940f, 840f), NCyan);
        Image button = Tab(nameCard, "RecoveryButton", "name.recovery", new Vector2(0f, -330f), new Vector2(520f, 90f), 44f);
        button.color = NViolet;
        SetOnlyListener(button.GetComponent<Button>(), card.Open);
        nameCard.Find("Close").SetAsLastSibling();
    }

    private static RecoveryMenu BuildRecoveryCard(Transform popup, Transform nameCard, TMP_FontAsset pixel)
    {
        RectTransform card = Child(popup, RecoveryMarker);
        card.SetSiblingIndex(nameCard.GetSiblingIndex() + 1);
        NeonCard(card, new Vector2(940f, 940f), NViolet);
        RecoveryMenu menu = Get<RecoveryMenu>(card) ?? card.gameObject.AddComponent<RecoveryMenu>();
        menu.back = nameCard.gameObject;

        TMP_Text title = Get<TMP_Text>(card.Find("Title")) ?? PixelLabel(card, "Title", "recovery.title");
        SetKey(title, "recovery.title");
        NeonTitle(title, Color.white, 70f);

        // The code this phone made, big enough to copy by hand.
        TMP_Text code = Get<TMP_Text>(card.Find("Code")) ?? PixelLabel(card, "Code", "");
        if (code.TryGetComponent(out LocalizedText codeText))
            Object.DestroyImmediate(codeText);
        code.text = "XXXX-XXXX-XXXX";
        SetRect(code.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 240f), new Vector2(860f, 110f));
        StyleText(code, 84f, NCyan, TextAlignmentOptions.Center);
        code.textWrappingMode = TextWrappingModes.NoWrap;
        menu.code = code;

        Image get = Tab(card, "Get", "recovery.get", new Vector2(0f, 110f), new Vector2(380f, 110f), 52f);
        get.color = NCyan;
        menu.getButton = DimWhenDisabled(get.GetComponent<Button>());
        SetOnlyListener(menu.getButton, menu.OnClickGet);

        TMP_InputField input = CodeInput(card, pixel);
        menu.input = input;

        Image restore = Tab(card, "Restore", "recovery.restore", new Vector2(0f, -200f), new Vector2(380f, 110f), 52f);
        restore.color = NGreen;
        menu.restoreButton = DimWhenDisabled(restore.GetComponent<Button>());
        SetOnlyListener(menu.restoreButton, menu.OnClickRestore);

        TMP_Text status = Get<TMP_Text>(card.Find("Status")) ?? PixelLabel(card, "Status", "");
        if (status.TryGetComponent(out LocalizedText statusText))
            Object.DestroyImmediate(statusText); // set by RecoveryMenu
        SetRect(status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -340f), new Vector2(860f, 130f));
        StyleText(status, 40f, NMuted, TextAlignmentOptions.Center);
        status.textWrappingMode = TextWrappingModes.Normal;
        menu.status = status;

        if (card.Find("Close") == null)
            AddCloseButton(card);
        Transform close = card.Find("Close");
        if (close.TryGetComponent(out ClosePopupButton closer))
            Object.DestroyImmediate(closer);
        SetOnlyListener(close.GetComponent<Button>(), menu.OnClickBack);
        NeonClose(close);
        close.SetAsLastSibling();

        card.gameObject.SetActive(false);
        EditorUtility.SetDirty(menu);
        return menu;
    }

    private static Button DimWhenDisabled(Button button)
    {
        var colors = button.colors;
        colors.disabledColor = new Color(1f, 1f, 1f, 0.3f);
        button.colors = colors;
        return button;
    }

    // Same look as the name box, upper case only.
    private static TMP_InputField CodeInput(Transform card, TMP_FontAsset pixel)
    {
        Transform existing = card.Find("Input");
        GameObject box = existing != null ? existing.gameObject : TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        box.name = "Input";
        box.transform.SetParent(card, false);
        foreach (Transform child in box.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = card.gameObject.layer;
        var boxRect = (RectTransform)box.transform;
        SetRect(boxRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -50f), new Vector2(800f, 120f));
        Image boxImage = Neon(boxRect, NViolet, true, 1.2f);
        boxImage.raycastTarget = true;

        TMP_InputField input = box.GetComponent<TMP_InputField>();
        input.targetGraphic = boxImage;
        input.characterLimit = CloudScores.CodeLength + 4;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.contentType = TMP_InputField.ContentType.Standard;
        input.characterValidation = TMP_InputField.CharacterValidation.None;
        input.keyboardType = TouchScreenKeyboardType.ASCIICapable;
        input.onFocusSelectAll = false;
        input.caretColor = NViolet;
        input.customCaretColor = true;
        input.caretWidth = 4;
        input.selectionColor = new Color(NViolet.r, NViolet.g, NViolet.b, 0.35f);
        var area = (RectTransform)box.transform.Find("Text Area");
        area.offsetMin = new Vector2(30f, 10f);
        area.offsetMax = new Vector2(-30f, -10f);
        foreach (TMP_Text text in new[] { input.textComponent, (TMP_Text)input.placeholder })
        {
            text.font = pixel;
            text.fontSharedMaterial = pixel.material;
            StyleText(text, 60f, Color.white, TextAlignmentOptions.Center, upper: true);
            text.textWrappingMode = TextWrappingModes.NoWrap;
        }
        var placeholder = (TMP_Text)input.placeholder;
        SetKey(placeholder, "recovery.enter");
        placeholder.color = new Color(NMuted.r, NMuted.g, NMuted.b, 0.6f);
        input.pointSize = 60f;
        return input;
    }
}
