using System.Linq;
using NUnit.Framework;
using UnityEngine;

// Edit mode tests for rules that need no scene. Run them from Window > General > Test Runner,
// or headless: Unity -batchmode -projectPath . -runTests -testPlatform EditMode -testResults results.xml
public class GameRulesTests
{
    // Tests touch a few saved settings; put back what the editor had.
    private static readonly string[] SavedKeys = { "ARTetris.Sound", "ARTetris.Language" };
    private readonly System.Collections.Generic.Dictionary<string, int> saved = new System.Collections.Generic.Dictionary<string, int>();
    private float volume;

    [SetUp]
    public void Remember()
    {
        saved.Clear();
        foreach (string key in SavedKeys)
            if (PlayerPrefs.HasKey(key))
                saved[key] = PlayerPrefs.GetInt(key);
        volume = AudioListener.volume;
    }

    [TearDown]
    public void Restore()
    {
        foreach (string key in SavedKeys)
        {
            if (saved.TryGetValue(key, out int value))
                PlayerPrefs.SetInt(key, value);
            else
                PlayerPrefs.DeleteKey(key);
        }
        PlayerPrefs.Save();
        AudioListener.volume = volume;
        if (saved.TryGetValue("ARTetris.Language", out int language))
            Localization.Set((Language)language);
    }

    // ---------- difficulty and speed ----------

    [Test]
    public void DifficultyMultipliers()
    {
        Assert.AreEqual(1f, Difficulty.PointScale(Difficulty.Easy));
        Assert.AreEqual(1.5f, Difficulty.PointScale(Difficulty.Normal));
        Assert.AreEqual(2f, Difficulty.PointScale(Difficulty.Hard));
        Assert.AreEqual(2f, Difficulty.TimeScale(Difficulty.Hard));
        Assert.IsTrue(Difficulty.ExtraShapes(Difficulty.Hard));
        Assert.IsFalse(Difficulty.ExtraShapes(Difficulty.Normal));
    }

    [Test]
    public void FallSpeedGetsFasterEveryThousandPoints()
    {
        Assert.AreEqual(0, FallSpeed.Level(999));
        Assert.AreEqual(1, FallSpeed.Level(1000));
        Assert.AreEqual(1f, FallSpeed.Interval(1f, 0), 1e-5f);
        Assert.AreEqual(0.85f, FallSpeed.Interval(1f, 1000), 1e-5f);
        Assert.AreEqual(0.7225f, FallSpeed.Interval(1f, 2500), 1e-5f);
    }

    [Test]
    public void FallSpeedNeverGoesBelowTheFloor()
    {
        Assert.AreEqual(0.12f, FallSpeed.Interval(1f, 1_000_000), 1e-5f);
    }

    // ---------- modes ----------

    [TestCase(0f, "0:00.0")]
    [TestCase(65.43f, "1:05.4")]
    [TestCase(59.96f, "1:00.0")]
    [TestCase(-3f, "0:00.0")]
    public void SprintTimeFormat(float seconds, string expected)
    {
        Assert.AreEqual(expected, GameModes.FormatTime(seconds));
    }

    [Test]
    public void PuzzleShapesAreConnectedAndStartAtTheOrigin()
    {
        Assert.AreEqual(31, BlockPuzzle.ShapeCount);
        for (int shape = 0; shape < BlockPuzzle.ShapeCount; shape++)
        {
            Vector2Int[] cells = BlockPuzzle.ShapeCells(shape);

            Assert.AreEqual(cells.Length, cells.Distinct().Count(), "shape {0} repeats a cell", shape);
            Assert.AreEqual(0, cells.Min(c => c.x), "shape {0}", shape);
            Assert.AreEqual(0, cells.Min(c => c.y), "shape {0}", shape);
            var reached = new System.Collections.Generic.HashSet<Vector2Int> { cells[0] };
            bool grew = true;
            while (grew)
            {
                grew = false;
                foreach (Vector2Int c in cells)
                    if (!reached.Contains(c) && reached.Any(r => Mathf.Abs(r.x - c.x) + Mathf.Abs(r.y - c.y) == 1))
                        grew = reached.Add(c);
            }
            Assert.AreEqual(cells.Length, reached.Count, "shape {0} is not in one piece", shape);
        }
    }

    // ---------- settings ----------

    [Test]
    public void SoundChoiceIsSavedAndApplied()
    {
        SoundSetting.Enabled = false;
        Assert.AreEqual(0, PlayerPrefs.GetInt("ARTetris.Sound"));
        Assert.AreEqual(0f, AudioListener.volume);
        SoundSetting.Enabled = true;
        Assert.IsTrue(SoundSetting.Enabled);
        Assert.AreEqual(1f, AudioListener.volume);
    }

    [Test]
    public void SoundIsOnByDefault()
    {
        PlayerPrefs.DeleteKey("ARTetris.Sound");
        Assert.IsTrue(SoundSetting.Enabled);
    }

    [Test]
    public void EveryTextHasBothLanguages()
    {
        string[] texts = Localization.AllTexts().ToArray();
        Assert.AreEqual(0, texts.Length % 2);
        Assert.IsTrue(texts.All(t => !string.IsNullOrWhiteSpace(t)));
    }

    [Test]
    public void LanguageSwitch()
    {
        Localization.Set(Language.English);
        Assert.AreEqual("Restore", Localization.Get("recovery.restore"));
        Localization.Set(Language.Vietnamese);
        Assert.AreEqual("Khôi phục", Localization.Get("recovery.restore"));
    }

    // ---------- player name and recovery code (same rules as the server) ----------

    [Test]
    public void NameIsTrimmed()
    {
        Assert.AreEqual("Đức Anh", CloudScores.NormalizeName("  Đức   Anh "));
    }

    [TestCase("Thanh Tú", CloudScores.NameResult.Ok)]
    [TestCase("Nam_99", CloudScores.NameResult.Ok)]
    [TestCase("ab", CloudScores.NameResult.TooShort)]
    [TestCase("aaaaaaaaaaaaaaaaa", CloudScores.NameResult.TooShort)]
    [TestCase("tú!", CloudScores.NameResult.BadChars)]
    public void LocalNameCheck(string name, CloudScores.NameResult expected)
    {
        Assert.AreEqual(expected, CloudScores.LocalCheck(name));
    }

    [TestCase("ABCD-EFGH-JKMN", true)]
    [TestCase(" abcd efgh jkmn ", true)]
    [TestCase("ABCDEFGHJKMN", true)]
    [TestCase("ABCD-EFGH", false)]
    [TestCase("IIII-OOOO-0000", false)]
    [TestCase("", false)]
    public void RecoveryCodeShape(string code, bool expected)
    {
        Assert.AreEqual(expected, CloudScores.IsCodeWellFormed(code));
    }

    [Test]
    public void RecoveryCodeIsCleaned()
    {
        Assert.AreEqual("ABCDEFGHJKMN", CloudScores.CleanCode("abcd-efgh jkmn"));
    }

    // ---------- AI board risk ----------

    [Test]
    public void RiskModelLoads()
    {
        Assert.IsNotNull(BoardRiskModel.Load());
    }

    [Test]
    public void RiskIsLowOnALowBoardAndHighWhenTheSpawnIsNearlyBlocked()
    {
        BoardRiskModel model = BoardRiskModel.Load();
        var board = Enumerable.Range(0, 10).Select(_ => new Column()).ToArray();
        Assert.Less(model.Predict(board), 0.1f);

        var cell = new GameObject("risk test cell");
        try
        {
            // Four rows with the last column open (full rows would clear) are still safe.
            for (int x = 0; x < board.Length - 1; x++)
                for (int y = 0; y < 4; y++)
                    board[x].row[y] = cell.transform;
            Assert.Less(model.Predict(board), 0.1f);

            // Shapes spawn in columns 3..6 from row 14 up, so a tower of 12 there is nearly lost.
            for (int x = 3; x <= 6; x++)
                for (int y = 4; y < 12; y++)
                    board[x].row[y] = cell.transform;
            Assert.Greater(model.Predict(board), 0.5f);
        }
        finally
        {
            Object.DestroyImmediate(cell);
        }
    }
}
