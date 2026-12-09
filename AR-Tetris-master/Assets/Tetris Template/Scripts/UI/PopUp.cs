using UnityEngine;

public class PopUp : MonoBehaviour
{
    public GameObject gameOverPopUp;
    public GameObject settingsPopUp;
    public GameObject playerStatsPopUp;
    public GameObject difficultyPopUp;
    [Tooltip("Sprint and Puzzle (main menu Arcade button).")]
    public GameObject arcadePopUp;
    public GameObject ARinfoPopUp;
    [Tooltip("Asks before leaving a game in progress.")]
    public GameObject quitConfirmPopUp;
    [Tooltip("Online ranking (RankingMenu).")]
    public GameObject rankingPopUp;

    public void ActivateGameOverPopUp() => Show(gameOverPopUp);
    public void ActivateSettingsPopUp() => Show(settingsPopUp);
    public void ActivatePlayerStatsPopUp() => Show(playerStatsPopUp);
    public void ActivateDifficultyPopUp() => Show(difficultyPopUp);
    public void ActivateArcadePopUp() => Show(arcadePopUp);
    public void ARInfoButtonPopUp() => Show(ARinfoPopUp);
    public void ActivateQuitConfirmPopUp() => Show(quitConfirmPopUp);
    public void ActivateRankingPopUp() => Show(rankingPopUp);

    public void DeactivatePlayerStatsPopUp() => Hide(playerStatsPopUp);
    public void DeactivateDifficultyPopUp() => Hide(difficultyPopUp);
    public void DeactivateArcadePopUp() => Hide(arcadePopUp);

    private static void Show(GameObject popUp)
    {
        if (popUp == null)
            return;
        popUp.transform.parent.gameObject.SetActive(true);
        popUp.SetActive(true);
        Managers.UI.activePopUp = popUp;
    }

    private static void Hide(GameObject popUp)
    {
        if (popUp == null)
            return;
        popUp.transform.parent.gameObject.SetActive(false);
        popUp.SetActive(false);
    }
}
