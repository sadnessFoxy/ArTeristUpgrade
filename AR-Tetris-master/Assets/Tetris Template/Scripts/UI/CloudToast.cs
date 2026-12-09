using System.Collections;
using TMPro;
using UnityEngine;

// Small note above the menu bar when a score queued earlier reaches the ranking.
// Never shown during play.
[RequireComponent(typeof(CanvasGroup))]
public class CloudToast : MonoBehaviour
{
    private const float FadeSeconds = 0.25f;
    private const float HoldSeconds = 2.5f;

    public TMP_Text label;

    private CanvasGroup group;
    private Coroutine showing;

    void Awake()
    {
        group = GetComponent<CanvasGroup>();
        group.alpha = 0f;
        group.blocksRaycasts = false;
    }

    void OnEnable()
    {
        CloudScores.Ranked += OnRanked;
    }

    void OnDisable()
    {
        CloudScores.Ranked -= OnRanked;
        if (group != null)
            group.alpha = 0f;
    }

    private void OnRanked(string board, int rank)
    {
        if (!(Managers.Game.State is MenuState) || Managers.UI.IsPopupOpen)
            return;
        label.text = string.Format(Localization.Get("rank.updated"), rank, RankingMenu.BoardLabel(board));
        if (showing != null)
            StopCoroutine(showing);
        showing = StartCoroutine(Show());
    }

    private IEnumerator Show()
    {
        for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
        {
            group.alpha = t / FadeSeconds;
            yield return null;
        }
        group.alpha = 1f;
        yield return new WaitForSecondsRealtime(HoldSeconds);
        for (float t = 0f; t < FadeSeconds; t += Time.unscaledDeltaTime)
        {
            group.alpha = 1f - t / FadeSeconds;
            yield return null;
        }
        group.alpha = 0f;
        showing = null;
    }
}
