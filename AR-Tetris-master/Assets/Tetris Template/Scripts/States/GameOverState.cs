using UnityEngine;
using System.Collections;
using System;

public class GameOverState : _StatesBase {

	#region implemented abstract members of _StatesBase
	public override void OnActivate ()
	{
        Managers.Game.isGameActive = false;
        if (GameModes.CountsForHighScore)
            Managers.Game.stats.TrySetHighScore(Managers.Score.currentScore);
        else if (GameModes.Current == GameMode.Puzzle)
            GameModes.RecordPuzzle(Managers.Score.currentScore);
        ReportToRanking();
        Managers.Game.stats.numberOfGames++;
        Managers.Game.SaveStats();
        Managers.UI.popUps.ActivateGameOverPopUp();
        if (GameModes.LastRunCompleted)
            Managers.Audio.PlayWinSound();
        else
            Managers.Audio.PlayLoseSound();
       
        // Debug.Log ("<color=green>Game Over State</color> OnActive");	
	}

    // A finished sprint counts its time, the other modes their score; sprints given up count nothing.
    private static void ReportToRanking()
    {
        GameMode mode = GameModes.Current;
        if (mode == GameMode.Sprint && !GameModes.LastRunCompleted)
            return;
        int value = mode == GameMode.Sprint
            ? Mathf.RoundToInt(GameModes.LastRunTime * 1000f)
            : Managers.Score.currentScore;
        if (mode != GameMode.Sprint && value <= 0)
            return;
        CloudScores.ReportRun(CloudScores.BoardFor(mode, GameManager.difficulty), value);
    }

	public override void OnDeactivate ()
    {
        Managers.Adv.ShowRewardedAd();
        // Debug.Log ("<color=red>Game Over State</color> OnDeactivate");
	}

	public override void OnUpdate ()
	{
		// Debug.Log ("<color=yellow>Game Over State</color> OnUpdate");
	}
	#endregion

}
