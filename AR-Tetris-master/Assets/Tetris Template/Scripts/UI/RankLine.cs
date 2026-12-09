using TMPro;
using UnityEngine;

// One line under the score on the game over card: sending, the new rank, or "offline, sent later".
// Tapping it opens the ranking of the run's board.
public class RankLine : MonoBehaviour
{
    public TMP_Text label;
    public RankingMenu ranking;

    private string board;

    public void Show(string runBoard)
    {
        board = runBoard;
        Refresh();
    }

    void OnEnable()
    {
        CloudScores.Changed += OnChanged;
        Localization.Changed += Refresh;
        Refresh();
    }

    void OnDisable()
    {
        CloudScores.Changed -= OnChanged;
        Localization.Changed -= Refresh;
    }

    public void OnClick()
    {
        if (board != null && ranking != null)
            ranking.Open(board, true);
    }

    private void OnChanged(string changed)
    {
        if (changed == board)
            Refresh();
    }

    private void Refresh()
    {
        if (label == null || board == null)
            return;

        string name = RankingMenu.BoardLabel(board);
        int rank = CloudScores.RankOf(board);
        switch (CloudScores.StatusOf(board))
        {
            case CloudScores.Status.Sending:
                label.text = Localization.Get("rank.sending");
                break;
            case CloudScores.Status.Offline:
                label.text = Localization.Get("rank.offline");
                break;
            default:
                label.text = rank > 0
                    ? string.Format(Localization.Get("rank.place"), rank, name)
                    : string.Format(Localization.Get("rank.view"), name);
                break;
        }
    }
}
