using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Online ranking card: mode tabs (and difficulty tabs for Classic), the top of the board with
// the player's row lit up, the player's own place below when outside the top, and what is
// going on with the connection. Offline it shows the last ranking it received.
public class RankingMenu : MonoBehaviour
{
    [Serializable]
    public class Row
    {
        public GameObject root;
        public Image background;
        public TMP_Text rank;
        public TMP_Text name;
        public TMP_Text score;
    }

    [Tooltip("Classic, Sprint, Puzzle.")]
    public Image[] modeTabs = new Image[3];
    [Tooltip("Easy, Normal, Hard (Classic only).")]
    public Image[] levelTabs = new Image[3];
    public GameObject levelRow;
    public Row[] rows = new Row[CloudScores.ListSize];
    [Tooltip("The player's own row when outside the list, or a score still waiting to be sent.")]
    public Row meRow;
    public GameObject gap;
    public TMP_Text status;
    public GameObject retryButton;

    public Color activeTab = new Color(0.98f, 0.75f, 0.14f);
    public Color idleTab = new Color(0.65f, 0.71f, 0.88f, 0.55f);
    public Color rowColor = new Color(0.39f, 0.45f, 0.75f, 0.25f);
    public Color meColor = new Color(0.98f, 0.75f, 0.14f, 0.55f);
    public Color meText = new Color(1f, 0.88f, 0.45f);

    private static readonly GameMode[] Modes = { GameMode.Classic, GameMode.Sprint, GameMode.Puzzle };
    private static readonly int[] Levels = { Difficulty.Easy, Difficulty.Normal, Difficulty.Hard };

    // Board shown when opened from the menu: the last one looked at or played.
    public static string LastBoard;

    private GameMode mode = GameMode.Classic;
    private int level = Difficulty.Easy;
    private bool loading;
    private bool failed;

    public string Board => CloudScores.BoardFor(mode, level);

    // Bar tile in the main menu.
    public void OpenFromMenu()
    {
        Managers.Audio.PlayUIClick();
        Open(LastBoard ?? CloudScores.BoardFor(GameMode.Classic, Difficulty.Easy), false);
    }

    // From the game over card: the board of the run that just ended, shown over the card.
    public void Open(string board, bool overGameOver)
    {
        Select(board);
        if (overGameOver)
            Managers.UI.OpenOverGameOver(gameObject);
        else
            Managers.UI.popUps.ActivateRankingPopUp();
    }

    void OnEnable()
    {
        CloudScores.Changed += OnChanged;
        CloudScores.Ranked += OnRanked;
        Load();
    }

    void OnDisable()
    {
        CloudScores.Changed -= OnChanged;
        CloudScores.Ranked -= OnRanked;
    }

    // A waiting score just reached the server: fetch the board again to show its place.
    private void OnRanked(string board, int rank)
    {
        if (board == Board)
            Load();
    }

    public void OnClickMode(int index)
    {
        Managers.Audio.PlayUIClick();
        mode = Modes[index];
        Load();
    }

    public void OnClickLevel(int index)
    {
        Managers.Audio.PlayUIClick();
        level = Levels[index];
        Load();
    }

    public void OnClickRetry()
    {
        Managers.Audio.PlayUIClick();
        Load();
    }

    private void Select(string board)
    {
        if (board.EndsWith("-sprint"))
            mode = GameMode.Sprint;
        else if (board.EndsWith("-puzzle"))
            mode = GameMode.Puzzle;
        else
        {
            mode = GameMode.Classic;
            level = board.EndsWith("-hard") ? Difficulty.Hard : board.EndsWith("-normal") ? Difficulty.Normal : Difficulty.Easy;
        }
    }

    // Shows what is cached at once, sends anything queued, then asks the server for fresh data.
    private void Load()
    {
        string board = Board;
        LastBoard = board;
        loading = true;
        failed = false;
        Render();
        CloudScores.Flush();
        CloudScores.Refresh(board, ok =>
        {
            if (this == null || Board != board)
                return;
            loading = false;
            failed = !ok;
            Render();
        });
    }

    private void OnChanged(string board)
    {
        if (board == Board)
            Render();
    }

    private void Render()
    {
        string board = Board;
        for (int i = 0; i < modeTabs.Length; i++)
            Tint(modeTabs[i], Modes[i] == mode);
        for (int i = 0; i < levelTabs.Length; i++)
            Tint(levelTabs[i], Levels[i] == level);
        if (levelRow != null)
            levelRow.SetActive(mode == GameMode.Classic);

        CloudScores.Ranking ranking = CloudScores.Cached(board);
        CloudScores.Entry[] entries = ranking?.entries ?? new CloudScores.Entry[0];
        for (int i = 0; i < rows.Length; i++)
        {
            bool shown = i < entries.Length;
            rows[i].root.SetActive(shown);
            if (shown)
                Fill(rows[i], entries[i].rank.ToString(), entries[i].me ? CloudScores.PlayerName : entries[i].name,
                     CloudScores.Format(board, entries[i].score), entries[i].me);
        }

        // The player's own place: outside the list, or a better score not sent yet.
        bool pending = CloudScores.IsPending(board, out int waiting);
        CloudScores.Entry me = ranking?.me;
        bool outside = me != null && me.rank > entries.Length;
        if (pending)
            Fill(meRow, "...", CloudScores.PlayerName + " · " + Localization.Get("ranking.pending"), CloudScores.Format(board, waiting), true);
        else if (outside)
            Fill(meRow, me.rank.ToString(), CloudScores.PlayerName, CloudScores.Format(board, me.score), true);
        meRow.root.SetActive(pending || outside);
        if (gap != null)
            gap.SetActive((pending || outside) && entries.Length > 0);

        bool noData = ranking == null;
        if (retryButton != null)
            retryButton.SetActive(failed && noData);
        status.text = StatusText(ranking, noData);
    }

    private string StatusText(CloudScores.Ranking ranking, bool noData)
    {
        if (loading && noData)
            return Localization.Get("ranking.loading");
        if (failed && noData)
            return Localization.Get("ranking.nonet");
        if (failed)
        {
            string time = DateTimeOffset.FromUnixTimeSeconds(ranking.time).ToLocalTime().ToString("HH:mm");
            return string.Format(Localization.Get("ranking.offline"), time);
        }
        if (!noData && ranking.entries.Length == 0)
            return Localization.Get("ranking.empty");
        return string.Format(Localization.Get("ranking.you"), CloudScores.PlayerName);
    }

    private void Fill(Row row, string rank, string name, string score, bool me)
    {
        row.rank.text = rank;
        row.name.text = name;
        row.score.text = score;
        Color text = me ? meText : Color.white;
        row.rank.color = row.name.color = row.score.color = text;
        if (row.background != null)
            row.background.color = me ? meColor : rowColor;
    }

    private void Tint(Image tab, bool active)
    {
        if (tab == null)
            return;
        tab.color = active ? activeTab : idleTab;
        TMP_Text label = tab.GetComponentInChildren<TMP_Text>(true);
        if (label != null)
            label.color = active ? Color.white : idleTab;
    }

    // "Classic Easy", "Sprint 40", "Blocks" in the current language.
    public static string BoardLabel(string board)
    {
        if (board.EndsWith("-sprint"))
            return Localization.Get("mode.sprint");
        if (board.EndsWith("-puzzle"))
            return Localization.Get("mode.puzzle");
        string level = board.EndsWith("-hard") ? "mode.hard" : board.EndsWith("-normal") ? "mode.normal" : "mode.easy";
        return Localization.Get("menu.classic") + " " + Localization.Get(level);
    }
}
