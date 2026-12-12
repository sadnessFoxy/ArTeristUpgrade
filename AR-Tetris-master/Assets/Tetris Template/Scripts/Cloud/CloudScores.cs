using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using UnityEngine;
using UnityEngine.Networking;

// Online leaderboard. A run that beats the player's own best for its board is queued on the
// device and sent in the background; nothing is lost offline. The queue is retried on start,
// on returning to the menu or the app, when the ranking is opened, and on a slow timer.
// The last ranking of each board is kept so it can be shown offline.
public static class CloudScores
{
    public const string DefaultUrl = "https://leaderboard-production-74887546.up.railway.app";
    private const string UrlKey = "ARTetris.Cloud.Url";       // optional override, e.g. a local server
    private const string PlayerKey = "ARTetris.Cloud.Player";
    private const string PendingKey = "ARTetris.Cloud.Pending";
    private const string NameKey = "ARTetris.Cloud.Name";
    public const int NameMin = 3, NameMax = 16;
    private const string BestKey = "ARTetris.Cloud.Best.";
    private const string CacheKey = "ARTetris.Cloud.Cache.";
    private const int Timeout = 8;
    public const int ListSize = 10;
    private static readonly float[] RetrySeconds = { 30f, 60f, 120f, 300f };

    public enum Status { Idle, Sending, Sent, Offline }
    public enum NameResult { Ok, Taken, TooShort, BadChars, NotAllowed, Offline, Busy }

    [Serializable] public class Entry { public int rank; public string name; public int score; public bool me; }
    [Serializable] public class Ranking { public Entry[] entries; public Entry me; public long time; }
    [Serializable] private class Pending { public string board; public int value; }
    [Serializable] private class PendingList { public List<Pending> items = new List<Pending>(); }
    [Serializable] private class Submission { public string board, player_id; public int score; }
    [Serializable] private class Receipt { public int best_score; public int rank; }
    [Serializable] private class NameChange { public string player_id, name; }
    [Serializable] private class NameCheck { public bool available; public string reason; public string name; }
    [Serializable] private class RecoveryRequest { public string player_id; }
    [Serializable] private class RecoveryCode { public string code; }
    [Serializable] private class RestoreRequest { public string code; }
    [Serializable] private class BoardScore { public string board; public int score; }
    [Serializable] private class Restored { public string player_id; public string name; public BoardScore[] scores; }

    public enum RestoreResult { Ok, Unknown, BadFormat, Offline, Busy }
    public const int CodeLength = 12;
    private const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    // Something changed for a board (status, cached ranking).
    public static event Action<string> Changed;
    // A queued score reached the server; carries the board and the new rank.
    public static event Action<string, int> Ranked;

    private static readonly Dictionary<string, Status> status = new Dictionary<string, Status>();
    private static readonly Dictionary<string, int> lastRank = new Dictionary<string, int>();
    private static Runner runner;
    private static bool sending;
    private static bool again;      // asked to send while a batch was on its way
    private static int failures;
    private static float nextTry;

    // ---------- boards ----------

    public static string Style => QuitGameButton.IsInLobby ? "2d" : "ar";

    public static string BoardFor(GameMode mode, int difficulty)
    {
        switch (mode)
        {
            case GameMode.Sprint: return Style + "-sprint";
            case GameMode.Puzzle: return Style + "-puzzle";
            default:
                return Style + (difficulty == Difficulty.Hard ? "-hard" : difficulty == Difficulty.Normal ? "-normal" : "-easy");
        }
    }

    public static bool LowerIsBetter(string board) => board.EndsWith("-sprint");

    // Score text as the board shows it (sprint boards hold milliseconds).
    public static string Format(string board, int value) =>
        LowerIsBetter(board) ? GameModes.FormatTime(value / 1000f) : value.ToString();

    // ---------- reporting a run ----------

    // Called when a run ends. Only a new personal best for the board is sent.
    public static void ReportRun(string board, int value)
    {
        int best = PlayerPrefs.GetInt(BestKey + board, -1);
        bool better = best < 0 || (LowerIsBetter(board) ? value < best : value > best);
        if (!better)
            return;

        PlayerPrefs.SetInt(BestKey + board, value);
        PendingList list = LoadPending();
        list.items.RemoveAll(p => p.board == board);
        list.items.Add(new Pending { board = board, value = value });
        SavePending(list);
        failures = 0;
        Flush();
    }

    public static Status StatusOf(string board) => status.TryGetValue(board, out Status s) ? s : Status.Idle;

    public static bool IsPending(string board, out int value)
    {
        foreach (Pending p in LoadPending().items)
            if (p.board == board)
            {
                value = p.value;
                return true;
            }
        value = 0;
        return false;
    }

    public static bool HasPending => LoadPending().items.Count > 0;

    // Rank from the last answer for this board, -1 if unknown.
    public static int RankOf(string board)
    {
        if (lastRank.TryGetValue(board, out int rank))
            return rank;
        Ranking cached = Cached(board);
        return cached?.me != null ? cached.me.rank : -1;
    }

    // ---------- sending ----------

    public static void Flush()
    {
        if (sending)
        {
            again = true;
            return;
        }
        if (HasPending)
            Run(SendPending());
    }

    // Runs a send that was asked for while the last one was busy, without waiting for the timer.
    private static void Finish()
    {
        sending = false;
        if (again)
        {
            again = false;
            Flush();
        }
    }

    private static IEnumerator SendPending()
    {
        sending = true;
        string url = BaseUrl;
        foreach (Pending p in LoadPending().items)
        {
            SetStatus(p.board, Status.Sending);
            var data = new Submission { board = p.board, player_id = PlayerId, score = p.value };
            using var post = new UnityWebRequest(url + "/v1/scores", UnityWebRequest.kHttpVerbPOST);
            post.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
            post.downloadHandler = new DownloadHandlerBuffer();
            post.SetRequestHeader("Content-Type", "application/json");
            post.timeout = Timeout;
            yield return post.SendWebRequest();

            bool rejected = post.responseCode == 422; // never valid: drop it instead of retrying forever
            if (post.result != UnityWebRequest.Result.Success && !rejected)
            {
                foreach (Pending left in LoadPending().items)
                    SetStatus(left.board, Status.Offline);
                failures++;
                nextTry = Time.unscaledTime + RetrySeconds[Mathf.Min(failures, RetrySeconds.Length) - 1];
                Finish();
                yield break;
            }

            PendingList list = LoadPending();
            list.items.RemoveAll(q => q.board == p.board && q.value == p.value);
            SavePending(list);
            if (rejected)
            {
                SetStatus(p.board, Status.Idle);
                continue;
            }
            Receipt receipt = Read<Receipt>(post.downloadHandler.text);
            int rank = receipt != null ? receipt.rank : -1;
            lastRank[p.board] = rank;
            SetStatus(p.board, Status.Sent);
            if (rank > 0)
                Ranked?.Invoke(p.board, rank);
        }
        failures = 0;
        again = true; // a run may have been queued while this batch was on its way
        Finish();
    }

    // ---------- reading the ranking ----------

    public static Ranking Cached(string board)
    {
        string json = PlayerPrefs.GetString(CacheKey + board, "");
        return json.Length > 0 ? Read<Ranking>(json) : null;
    }

    // Loads the top of the board plus the player's own place; the answer is cached.
    public static void Refresh(string board, Action<bool> done)
    {
        Run(Fetch(board, done));
    }

    private static IEnumerator Fetch(string board, Action<bool> done)
    {
        string query = "/v1/leaderboard?board=" + board + "&limit=" + ListSize + "&player_id=" + PlayerId;
        using var get = UnityWebRequest.Get(BaseUrl + query);
        get.timeout = Timeout;
        yield return get.SendWebRequest();

        Ranking ranking = get.result == UnityWebRequest.Result.Success ? Read<Ranking>(get.downloadHandler.text) : null;
        if (ranking?.entries == null)
        {
            done?.Invoke(false);
            yield break;
        }
        if (ranking.me != null && ranking.me.rank <= 0)
            ranking.me = null; // JsonUtility fills a missing object with defaults
        ranking.time = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        PlayerPrefs.SetString(CacheKey + board, JsonUtility.ToJson(ranking));
        PlayerPrefs.Save();
        if (ranking.me != null)
            lastRank[board] = ranking.me.rank;
        Changed?.Invoke(board);
        done?.Invoke(true);
    }

    // ---------- helpers ----------

    public static string PlayerId
    {
        get
        {
            string id = PlayerPrefs.GetString(PlayerKey);
            if (Guid.TryParseExact(id, "N", out _))
                return id;
            id = Guid.NewGuid().ToString("N");
            PlayerPrefs.SetString(PlayerKey, id);
            PlayerPrefs.Save();
            return id;
        }
    }

    public static string DefaultName => "Player-" + PlayerId.Substring(0, 6).ToUpperInvariant();

    // The name the player picked in Settings, or the generated one.
    public static string PlayerName
    {
        get
        {
            string name = PlayerPrefs.GetString(NameKey, "");
            return name.Length > 0 ? name : DefaultName;
        }
    }

    // Raised when the player's name changes.
    public static event Action NameChanged;

    // ---------- player name ----------

    // Trims and joins spaces; the server applies the same rules and has the last word.
    public static string NormalizeName(string raw)
    {
        string name = (raw ?? "").Normalize(NormalizationForm.FormC);
        return System.Text.RegularExpressions.Regex.Replace(name, @"\s+", " ").Trim();
    }

    // Checks that can be made without the server: length and characters.
    public static NameResult LocalCheck(string name)
    {
        if (name.Length < NameMin || name.Length > NameMax)
            return NameResult.TooShort;
        foreach (char c in name)
            if (!char.IsLetterOrDigit(c) && c != ' ' && c != '_' && c != '.')
                return NameResult.BadChars;
        return NameResult.Ok;
    }

    // Asks the server whether nobody else uses the name (and it is allowed).
    public static void CheckName(string name, Action<NameResult> done)
    {
        Run(CheckingName(NormalizeName(name), done));
    }

    private static IEnumerator CheckingName(string name, Action<NameResult> done)
    {
        string query = "/v1/names/check?name=" + UnityWebRequest.EscapeURL(name) + "&player_id=" + PlayerId;
        using var get = UnityWebRequest.Get(BaseUrl + query);
        get.timeout = Timeout;
        yield return get.SendWebRequest();
        if (get.responseCode == 429)
        {
            done?.Invoke(NameResult.Busy);
            yield break;
        }
        NameCheck check = get.result == UnityWebRequest.Result.Success ? Read<NameCheck>(get.downloadHandler.text) : null;
        done?.Invoke(check == null ? NameResult.Offline : check.available ? NameResult.Ok : Problem(check.reason));
    }

    // Claims the name on the server and keeps it on the device.
    public static void SetName(string name, Action<NameResult> done)
    {
        Run(SettingName(NormalizeName(name), done));
    }

    private static IEnumerator SettingName(string name, Action<NameResult> done)
    {
        var data = new NameChange { player_id = PlayerId, name = name };
        using var put = new UnityWebRequest(BaseUrl + "/v1/players/name", UnityWebRequest.kHttpVerbPUT);
        put.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
        put.downloadHandler = new DownloadHandlerBuffer();
        put.SetRequestHeader("Content-Type", "application/json");
        put.timeout = Timeout;
        yield return put.SendWebRequest();

        NameResult result;
        switch (put.responseCode)
        {
            case 200:
                NameCheck saved = Read<NameCheck>(put.downloadHandler.text);
                PlayerPrefs.SetString(NameKey, saved != null && !string.IsNullOrEmpty(saved.name) ? saved.name : name);
                PlayerPrefs.Save();
                result = NameResult.Ok;
                break;
            case 409: result = NameResult.Taken; break;
            case 422: result = Problem(Read<ErrorDetail>(put.downloadHandler.text)?.detail); break;
            case 429: result = NameResult.Busy; break;
            default: result = NameResult.Offline; break;
        }
        if (result == NameResult.Ok)
            NameChanged?.Invoke();
        done?.Invoke(result);
    }

    [Serializable] private class ErrorDetail { public string detail; }

    // ---------- recovery code ----------

    // Upper case without spaces or dashes; the server accepts the same forms.
    public static string CleanCode(string raw)
    {
        var sb = new StringBuilder();
        foreach (char c in raw ?? "")
            if (!char.IsWhiteSpace(c) && c != '-')
                sb.Append(char.ToUpperInvariant(c));
        return sb.ToString();
    }

    public static bool IsCodeWellFormed(string raw)
    {
        string code = CleanCode(raw);
        if (code.Length != CodeLength)
            return false;
        foreach (char c in code)
            if (CodeAlphabet.IndexOf(c) < 0)
                return false;
        return true;
    }

    // Asks the server for a new code (the old one stops working). Null when offline or busy.
    public static void GetRecoveryCode(Action<string> done)
    {
        Run(GettingCode(done));
    }

    private static IEnumerator GettingCode(Action<string> done)
    {
        var data = new RecoveryRequest { player_id = PlayerId };
        using var post = new UnityWebRequest(BaseUrl + "/v1/players/recovery", UnityWebRequest.kHttpVerbPOST);
        post.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
        post.downloadHandler = new DownloadHandlerBuffer();
        post.SetRequestHeader("Content-Type", "application/json");
        post.timeout = Timeout;
        yield return post.SendWebRequest();
        RecoveryCode code = post.responseCode == 200 ? Read<RecoveryCode>(post.downloadHandler.text) : null;
        done?.Invoke(code?.code);
    }

    // Takes over the player behind the code: id, name and best scores come back to this device.
    public static void Restore(string code, Action<RestoreResult> done)
    {
        if (!IsCodeWellFormed(code))
        {
            done?.Invoke(RestoreResult.BadFormat);
            return;
        }
        Run(Restoring(CleanCode(code), done));
    }

    private static IEnumerator Restoring(string code, Action<RestoreResult> done)
    {
        var data = new RestoreRequest { code = code };
        using var post = new UnityWebRequest(BaseUrl + "/v1/players/restore", UnityWebRequest.kHttpVerbPOST);
        post.uploadHandler = new UploadHandlerRaw(Encoding.UTF8.GetBytes(JsonUtility.ToJson(data)));
        post.downloadHandler = new DownloadHandlerBuffer();
        post.SetRequestHeader("Content-Type", "application/json");
        post.timeout = Timeout;
        yield return post.SendWebRequest();

        switch (post.responseCode)
        {
            case 200:
                Restored restored = Read<Restored>(post.downloadHandler.text);
                if (restored == null || !Guid.TryParseExact(restored.player_id, "N", out _))
                {
                    done?.Invoke(RestoreResult.Offline);
                    yield break;
                }
                Adopt(restored);
                done?.Invoke(RestoreResult.Ok);
                break;
            case 404: done?.Invoke(RestoreResult.Unknown); break;
            case 422: done?.Invoke(RestoreResult.BadFormat); break;
            case 429: done?.Invoke(RestoreResult.Busy); break;
            default: done?.Invoke(RestoreResult.Offline); break;
        }
    }

    // Scores still queued on this device were played by the same person, so they stay queued
    // and go out under the restored id. Each board keeps the better of the two bests.
    private static void Adopt(Restored restored)
    {
        PlayerPrefs.SetString(PlayerKey, restored.player_id);
        if (string.IsNullOrEmpty(restored.name))
            PlayerPrefs.DeleteKey(NameKey);
        else
            PlayerPrefs.SetString(NameKey, restored.name);

        foreach (BoardScore entry in restored.scores ?? new BoardScore[0])
        {
            int local = PlayerPrefs.GetInt(BestKey + entry.board, -1);
            bool better = local < 0 || (LowerIsBetter(entry.board) ? entry.score < local : entry.score > local);
            if (better)
                PlayerPrefs.SetInt(BestKey + entry.board, entry.score);
        }
        foreach (string board in AllBoards)
            PlayerPrefs.DeleteKey(CacheKey + board); // cached "me" rows belonged to the old id
        PlayerPrefs.Save();
        lastRank.Clear();
        NameChanged?.Invoke();
        foreach (string board in AllBoards)
            Changed?.Invoke(board);
        Flush();
    }

    private static IEnumerable<string> AllBoards
    {
        get
        {
            foreach (string style in new[] { "2d-", "ar-" })
                foreach (string board in new[] { "easy", "normal", "hard", "sprint", "puzzle" })
                    yield return style + board;
        }
    }

    private static NameResult Problem(string reason)
    {
        switch (reason)
        {
            case "taken": return NameResult.Taken;
            case "length": return NameResult.TooShort;
            case "chars": return NameResult.BadChars;
            default: return NameResult.NotAllowed;
        }
    }

    // The built-in server, or an override (plain http only to this machine, for testing).
    private static string BaseUrl
    {
        get
        {
            string url = PlayerPrefs.GetString(UrlKey, "").Trim().TrimEnd('/');
            if (Uri.TryCreate(url, UriKind.Absolute, out Uri uri) &&
                (uri.Scheme == Uri.UriSchemeHttps || (uri.IsLoopback && uri.Scheme == Uri.UriSchemeHttp)))
                return url;
            return DefaultUrl;
        }
    }

    private static void SetStatus(string board, Status value)
    {
        status[board] = value;
        Changed?.Invoke(board);
    }

    private static PendingList LoadPending()
    {
        PendingList list = Read<PendingList>(PlayerPrefs.GetString(PendingKey, ""));
        return list ?? new PendingList();
    }

    private static void SavePending(PendingList list)
    {
        PlayerPrefs.SetString(PendingKey, JsonUtility.ToJson(list));
        PlayerPrefs.Save();
    }

    private static T Read<T>(string json) where T : class
    {
        if (string.IsNullOrEmpty(json))
            return null;
        try { return JsonUtility.FromJson<T>(json); }
        catch (ArgumentException) { return null; }
    }

    // Forgets queued scores, bests and cached rankings (tests start clean with this).
    public static void ResetLocal()
    {
        foreach (string board in AllBoards)
        {
            PlayerPrefs.DeleteKey(BestKey + board);
            PlayerPrefs.DeleteKey(CacheKey + board);
        }
        PlayerPrefs.DeleteKey(PendingKey);
        PlayerPrefs.DeleteKey(NameKey);
        status.Clear();
        lastRank.Clear();
        failures = 0;
        nextTry = 0f;
        again = false;
    }

    // ---------- background runner ----------

    private static void Run(IEnumerator routine)
    {
        if (runner == null)
        {
            var go = new GameObject("CloudScores") { hideFlags = HideFlags.HideInHierarchy };
            UnityEngine.Object.DontDestroyOnLoad(go);
            runner = go.AddComponent<Runner>();
        }
        runner.StartCoroutine(routine);
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void OnAppStart()
    {
        Flush();
    }

    // Retries the queue on a slow timer while the player is in a menu, and when the app comes back.
    private sealed class Runner : MonoBehaviour
    {
        void Update()
        {
            if (sending || failures == 0 || Time.unscaledTime < nextTry)
                return;
            bool inMenu = Managers.Game == null || !(Managers.Game.State is GamePlayState);
            if (inMenu)
                Flush();
        }

        void OnApplicationPause(bool paused)
        {
            if (!paused)
                Flush();
        }
    }
}
