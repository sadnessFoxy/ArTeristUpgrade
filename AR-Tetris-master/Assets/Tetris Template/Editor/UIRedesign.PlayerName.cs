using TMPro;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

// Twelfth step: player name. A name row at the bottom of Settings opens a card where the
// player types a new name; the server makes sure nobody else has it.
public static partial class UIRedesign
{
    private const string NameMarker = "Rename";

    [MenuItem("AR Tetris/Apply Player Name UI")]
    public static void RunPlayerNameUI()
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
                Transform settings = popup.Find("Settings");
                var settingsMenu = FindInScene<SettingsMenu>(scene);

                NameMenu card = BuildNameCard(popup, settings, pixel);
                NameRow(settings, settingsMenu, card);

                ApplyPixelFont(ui, pixel, callout, FindInScene<GameFeedback>(scene));
                AddMotion(ui, popup);
                if (Get<PopupAnimator>(card.transform) == null)
                    card.gameObject.AddComponent<PopupAnimator>();
            });
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Redesign] Player name UI done.");
    }

    public static bool IsPlayerNameUINeeded()
    {
        return AnySceneLacks(NameMarker);
    }

    // Settings grows a little: tiles move up, the name row sits underneath.
    private static void NameRow(Transform settings, SettingsMenu menu, NameMenu card)
    {
        NeonCard(settings, new Vector2(940f, 860f), NViolet);
        foreach (string tile in new[] { "Sound", "Vibration", "Blocks", "Language" })
        {
            var rect = (RectTransform)settings.Find(tile);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, 90f);
        }

        RectTransform row = Child(settings, "NameRow");
        SetRect(row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -270f), new Vector2(820f, 120f));
        if (Get<Button>(row) == null)
            row.gameObject.AddComponent<Button>();
        Image frame = Neon(row, NCyan, true, 1.2f);
        frame.raycastTarget = true;
        Button button = row.GetComponent<Button>();
        button.targetGraphic = frame;
        SetOnlyListener(button, menu.OpenNameMenu);

        TMP_Text caption = Get<TMP_Text>(row.Find("Caption")) ?? PixelLabel(row, "Caption", "settings.name");
        SetKey(caption, "settings.name");
        SetRect(caption.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(34f, 0f), new Vector2(150f, 80f));
        StyleText(caption, 42f, NMuted, TextAlignmentOptions.MidlineLeft, upper: true);

        TMP_Text value = Get<TMP_Text>(row.Find("Value")) ?? PixelLabel(row, "Value", "");
        if (value.TryGetComponent(out LocalizedText localized))
            Object.DestroyImmediate(localized);
        value.text = "Player-000000";
        SetRect(value.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(190f, 0f), new Vector2(500f, 90f));
        StyleText(value, 56f, Color.white, TextAlignmentOptions.MidlineLeft);
        value.textWrappingMode = TextWrappingModes.NoWrap;
        value.overflowMode = TextOverflowModes.Ellipsis;

        RectTransform icon = Child(row, "Edit");
        if (Get<Image>(icon) == null)
            icon.gameObject.AddComponent<Image>();
        StyleIcon(icon, "icon_edit", 72f);
        SetRect(icon, new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(-70f, 0f), new Vector2(72f, 72f));
        icon.GetComponent<Image>().color = NCyan;
        icon.GetComponent<Image>().raycastTarget = false;

        menu.playerName = value;
        menu.nameMenu = card;
        EditorUtility.SetDirty(menu);
    }

    private static NameMenu BuildNameCard(Transform popup, Transform settings, TMP_FontAsset pixel)
    {
        RectTransform card = Child(popup, NameMarker);
        card.SetSiblingIndex(settings.GetSiblingIndex() + 1);
        NeonCard(card, new Vector2(940f, 840f), NCyan); // room for the recovery button
        NameMenu menu = Get<NameMenu>(card) ?? card.gameObject.AddComponent<NameMenu>();
        menu.settings = settings.gameObject;

        TMP_Text title = Get<TMP_Text>(card.Find("Title")) ?? PixelLabel(card, "Title", "name.title");
        SetKey(title, "name.title");
        NeonTitle(title, Color.white, 70f);

        // Text box.
        Transform existing = card.Find("Input");
        GameObject box = existing != null ? existing.gameObject : TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        box.name = "Input";
        box.layer = card.gameObject.layer;
        box.transform.SetParent(card, false);
        foreach (Transform child in box.GetComponentsInChildren<Transform>(true))
            child.gameObject.layer = card.gameObject.layer;
        var boxRect = (RectTransform)box.transform;
        SetRect(boxRect, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 90f), new Vector2(800f, 130f));
        Image boxImage = Neon(boxRect, NCyan, true, 1.2f);
        boxImage.raycastTarget = true;

        TMP_InputField input = box.GetComponent<TMP_InputField>();
        input.targetGraphic = boxImage;
        input.characterLimit = CloudScores.NameMax;
        input.lineType = TMP_InputField.LineType.SingleLine;
        input.contentType = TMP_InputField.ContentType.Standard;
        input.onFocusSelectAll = false;
        input.caretColor = NCyan;
        input.customCaretColor = true;
        input.caretWidth = 4;
        input.selectionColor = new Color(NCyan.r, NCyan.g, NCyan.b, 0.35f);
        var area = (RectTransform)box.transform.Find("Text Area");
        area.offsetMin = new Vector2(30f, 10f);
        area.offsetMax = new Vector2(-30f, -10f);
        foreach (TMP_Text text in new[] { input.textComponent, (TMP_Text)input.placeholder })
        {
            text.font = pixel;
            text.fontSharedMaterial = pixel.material;
            StyleText(text, 64f, Color.white, TextAlignmentOptions.Center);
            text.textWrappingMode = TextWrappingModes.NoWrap;
        }
        var placeholder = (TMP_Text)input.placeholder;
        SetKey(placeholder, "name.placeholder");
        placeholder.color = new Color(NMuted.r, NMuted.g, NMuted.b, 0.6f);
        input.pointSize = 64f;
        menu.input = input;

        TMP_Text status = Get<TMP_Text>(card.Find("Status")) ?? PixelLabel(card, "Status", "name.hint");
        if (status.TryGetComponent(out LocalizedText localized))
            Object.DestroyImmediate(localized); // set by NameMenu
        SetRect(status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(860f, 70f));
        StyleText(status, 42f, NMuted, TextAlignmentOptions.Center);
        menu.status = status;

        Image save = Tab(card, "Save", "name.save", new Vector2(0f, -200f), new Vector2(360f, 116f), 56f);
        save.color = NGreen;
        Button saveButton = save.GetComponent<Button>();
        SetOnlyListener(saveButton, menu.OnClickSave);
        var colors = saveButton.colors;
        colors.disabledColor = new Color(1f, 1f, 1f, 0.3f);
        saveButton.colors = colors;
        menu.saveButton = saveButton;

        // The X goes back to Settings rather than closing everything.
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
}
