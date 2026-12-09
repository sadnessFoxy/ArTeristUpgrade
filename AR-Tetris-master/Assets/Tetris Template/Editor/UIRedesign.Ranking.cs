using TMPro;
using UnityEditor;
using UnityEditor.Events;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

// Eleventh step: online ranking. A podium tile in the menu bar (Profile gets its own icon so the
// two are not confused), the ranking card, the rank line on the game over card and a small toast.
public static partial class UIRedesign
{
    private const string RankingMarker = "Ranking";
    private const float RowStep = 78f;

    [MenuItem("AR Tetris/Apply Ranking UI")]
    public static void RunRankingUI()
    {
        ConfigureSprites();
        rounded = LoadSprite("ui_rounded");
        roundedOutline = LoadSprite("ui_rounded_outline");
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

                RankingMenu menu = BuildRankingCard(popup);
                var popUps = FindInScene<PopUp>(scene);
                popUps.rankingPopUp = menu.gameObject;
                EditorUtility.SetDirty(popUps);

                RankingTile(ui, menu);
                RankLineOnGameOver(scene, popup, menu);
                BuildCloudToast(ui);

                ApplyPixelFont(ui, pixel, callout, FindInScene<GameFeedback>(scene));
                AddMotion(ui, popup);
                if (Get<PopupAnimator>(menu.transform) == null)
                    menu.gameObject.AddComponent<PopupAnimator>();
            });
        }
        AssetDatabase.SaveAssets();
        Debug.Log("[UI Redesign] Ranking UI done.");
    }

    private static TMP_FontAsset rankingFont;

    // New labels start in the pixel font, so their sizes are final (no first-time rescale).
    private static TMP_Text PixelLabel(Transform parent, string name, string key)
    {
        TMP_Text label = NewLabel(parent, name, key);
        label.font = rankingFont;
        label.fontSharedMaterial = rankingFont.material;
        return label;
    }

    public static bool IsRankingUINeeded()
    {
        return AnySceneLacks(RankingMarker);
    }

    // ---------- card ----------

    private static RankingMenu BuildRankingCard(Transform popup)
    {
        RectTransform card = Child(popup, RankingMarker);
        card.SetSiblingIndex(popup.Find("GameOver").GetSiblingIndex() + 1);
        NeonCard(card, new Vector2(960f, 1460f), NAmber);
        RankingMenu menu = Get<RankingMenu>(card) ?? card.gameObject.AddComponent<RankingMenu>();

        TMP_Text title = Get<TMP_Text>(card.Find("Title")) ?? PixelLabel(card, "Title", "ranking.title");
        NeonTitle(title, Color.white, 70f);

        // Mode tabs, then difficulty tabs (Classic only).
        string[] modes = { "menu.classic", "mode.sprint", "mode.puzzle" };
        for (int i = 0; i < 3; i++)
        {
            int index = i;
            menu.modeTabs[i] = Tab(card, "Mode" + i, modes[i], new Vector2((i - 1) * 296f, 500f), new Vector2(276f, 96f), 50f);
            Button button = menu.modeTabs[i].GetComponent<Button>();
            while (button.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(button.onClick, 0);
            UnityEventTools.AddIntPersistentListener(button.onClick, menu.OnClickMode, index);
        }
        RectTransform levels = Child(card, "Levels");
        SetRect(levels, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 392f), new Vector2(760f, 80f));
        menu.levelRow = levels.gameObject;
        string[] levelKeys = { "mode.easy", "mode.normal", "mode.hard" };
        for (int i = 0; i < 3; i++)
        {
            menu.levelTabs[i] = Tab(levels, "Level" + i, levelKeys[i], new Vector2((i - 1) * 250f, 0f), new Vector2(230f, 76f), 42f);
            Button button = menu.levelTabs[i].GetComponent<Button>();
            while (button.onClick.GetPersistentEventCount() > 0)
                UnityEventTools.RemovePersistentListener(button.onClick, 0);
            UnityEventTools.AddIntPersistentListener(button.onClick, menu.OnClickLevel, i);
        }

        // Top ten, a gap, the player's own row, the status and a retry button.
        RectTransform list = Child(card, "List");
        SetRect(list, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        menu.rows = new RankingMenu.Row[CloudScores.ListSize];
        for (int i = 0; i < menu.rows.Length; i++)
            menu.rows[i] = RankRow(list, "Row" + i, 290f - i * RowStep);

        TMP_Text gap = Get<TMP_Text>(card.Find("Gap")) ?? PixelLabel(card, "Gap", "");
        Object.DestroyImmediate(gap.GetComponent<LocalizedText>());
        gap.text = "...";
        SetRect(gap.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -446f), new Vector2(860f, 40f));
        StyleText(gap, 48f, NMuted, TextAlignmentOptions.Center);
        menu.gap = gap.gameObject;
        menu.meRow = RankRow(card, "Me", -496f);

        TMP_Text status = Get<TMP_Text>(card.Find("Status")) ?? PixelLabel(card, "Status", "ranking.loading");
        Object.DestroyImmediate(status.GetComponent<LocalizedText>()); // set by RankingMenu
        SetRect(status.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -580f), new Vector2(860f, 60f));
        StyleText(status, 42f, NMuted, TextAlignmentOptions.Center);
        menu.status = status;

        Image retry = Tab(card, "Retry", "ranking.retry", new Vector2(0f, -660f), new Vector2(320f, 86f), 48f);
        retry.color = NCyan;
        SetOnlyListener(retry.GetComponent<Button>(), menu.OnClickRetry);
        menu.retryButton = retry.gameObject;

        if (card.Find("Close") == null)
            AddCloseButton(card);
        NeonClose(card.Find("Close"));
        card.Find("Close").SetAsLastSibling();

        card.gameObject.SetActive(false);
        EditorUtility.SetDirty(menu);
        return menu;
    }

    // Glowing tab with a label; RankingMenu tints it when picked.
    private static Image Tab(Transform parent, string name, string key, Vector2 position, Vector2 size, float textSize)
    {
        RectTransform tab = Child(parent, name);
        SetRect(tab, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), position, size);
        if (Get<Button>(tab) == null)
            tab.gameObject.AddComponent<Button>();
        Image image = Neon(tab, NAmber, true, 1f);
        image.raycastTarget = true;
        tab.GetComponent<Button>().targetGraphic = image;

        TMP_Text label = Get<TMP_Text>(tab.Find("Label")) ?? PixelLabel(tab, "Label", key);
        SetKey(label, key);
        SetRect(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        label.rectTransform.offsetMin = new Vector2(14f, 6f);
        label.rectTransform.offsetMax = new Vector2(-14f, -6f);
        StyleText(label, textSize, Color.white, TextAlignmentOptions.Center, upper: true);
        label.textWrappingMode = TextWrappingModes.NoWrap;
        return image;
    }

    private static RankingMenu.Row RankRow(Transform parent, string name, float y)
    {
        RectTransform row = Child(parent, name);
        SetRect(row, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, y), new Vector2(860f, 68f));
        Image background = StyleImage(row.gameObject, neon, new Color(1f, 1f, 1f, 0.2f), 2.4f, false);

        TMP_Text Cell(string cell, float x, float width, TextAlignmentOptions alignment)
        {
            TMP_Text text = Get<TMP_Text>(row.Find(cell)) ?? PixelLabel(row, cell, "");
            if (text.TryGetComponent(out LocalizedText localized))
                Object.DestroyImmediate(localized);
            SetRect(text.rectTransform, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(width, 64f));
            StyleText(text, 52f, Color.white, alignment);
            text.textWrappingMode = TextWrappingModes.NoWrap;
            return text;
        }

        return new RankingMenu.Row
        {
            root = row.gameObject,
            background = background,
            rank = Cell("Rank", 24f, 110f, TextAlignmentOptions.MidlineLeft),
            name = Cell("Name", 140f, 470f, TextAlignmentOptions.MidlineLeft),
            score = Cell("Score", 610f, 226f, TextAlignmentOptions.MidlineRight),
        };
    }

    // ---------- menu bar ----------

    private static void RankingTile(Transform ui, RankingMenu menu)
    {
        Transform bar = ui.Find(NeonMarker);
        RectTransform tile = Child(bar, "Ranking");
        if (Get<Button>(tile) == null)
            tile.gameObject.AddComponent<Button>();
        RectTransform icon = Child(tile, "Image");
        if (Get<Image>(icon) == null)
            icon.gameObject.AddComponent<Image>();
        BarTile(tile, bar, "icon_ranking", "menu.ranking", NAmber);
        Button button = tile.GetComponent<Button>();
        button.targetGraphic = tile.GetComponent<Image>();
        SetOnlyListener(button, menu.OpenFromMenu);

        // Settings, Profile, Ranking, then the AR guide.
        Transform profile = bar.Find("PlayerStat");
        Transform before = profile != null ? profile : bar.Find("Settings");
        tile.SetSiblingIndex(before.GetSiblingIndex() + 1);
        if (profile != null)
            StyleIcon(profile.Find("Image"), "icon_profile", 84f);
        if (profile != null)
            profile.Find("Image").GetComponent<Image>().color = NViolet;

        var layout = bar.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = bar.childCount > 3 ? 60f : 100f;
    }

    // ---------- game over ----------

    private static void RankLineOnGameOver(Scene scene, Transform popup, RankingMenu menu)
    {
        Transform card = popup.Find("GameOver");
        NeonCard(card, new Vector2(940f, 900f), NViolet);
        SetRect(card.Find("ScoreCaption").GetComponent<TMP_Text>().rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 232f), new Vector2(800f, 60f));
        SetRect(card.Find("Score").GetComponent<TMP_Text>().rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f),
                new Vector2(0f, 118f), new Vector2(800f, 170f));
        foreach (string name in new[] { "RestartButton", "HomeButton" })
        {
            var rect = (RectTransform)card.Find(name);
            rect.anchoredPosition = new Vector2(rect.anchoredPosition.x, -262f);
        }

        RectTransform line = Child(card, "RankLine");
        SetRect(line, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -40f), new Vector2(800f, 84f));
        if (Get<Button>(line) == null)
            line.gameObject.AddComponent<Button>();
        Image frame = Neon(line, NAmber, false, 1.2f);
        line.GetComponent<Button>().targetGraphic = frame;
        TMP_Text label = Get<TMP_Text>(line.Find("Label")) ?? PixelLabel(line, "Label", "");
        if (label.TryGetComponent(out LocalizedText localized))
            Object.DestroyImmediate(localized);
        SetRect(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        label.rectTransform.offsetMin = new Vector2(24f, 8f);
        label.rectTransform.offsetMax = new Vector2(-24f, -8f);
        StyleText(label, 43f, NAmber, TextAlignmentOptions.Center);
        label.textWrappingMode = TextWrappingModes.NoWrap;

        RankLine rank = Get<RankLine>(line) ?? line.gameObject.AddComponent<RankLine>();
        rank.label = label;
        rank.ranking = menu;
        SetOnlyListener(line.GetComponent<Button>(), rank.OnClick);
        EditorUtility.SetDirty(rank);

        var gameOver = FindInScene<GameOverPopUp>(scene);
        gameOver.rankLine = rank;
        EditorUtility.SetDirty(gameOver);
    }

    // ---------- toast ----------

    private static void BuildCloudToast(Transform ui)
    {
        RectTransform toast = Child(ui, "CloudToast");
        toast.SetSiblingIndex(ui.Find(NeonMarker).GetSiblingIndex() + 1);
        // Under the title, where neither menu has buttons.
        SetRect(toast, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -490f), new Vector2(900f, 84f));
        Neon(toast, NAmber, true, 1.2f);
        CanvasGroup group = Get<CanvasGroup>(toast) ?? toast.gameObject.AddComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
        TMP_Text label = Get<TMP_Text>(toast.Find("Label")) ?? PixelLabel(toast, "Label", "");
        if (label.TryGetComponent(out LocalizedText localized))
            Object.DestroyImmediate(localized);
        SetRect(label.rectTransform, Vector2.zero, Vector2.one, new Vector2(0.5f, 0.5f), Vector2.zero, Vector2.zero);
        label.rectTransform.offsetMin = new Vector2(24f, 6f);
        label.rectTransform.offsetMax = new Vector2(-24f, -6f);
        StyleText(label, 43f, Color.white, TextAlignmentOptions.Center);
        var component = Get<CloudToast>(toast) ?? toast.gameObject.AddComponent<CloudToast>();
        component.label = label;
        EditorUtility.SetDirty(component);
    }
}
