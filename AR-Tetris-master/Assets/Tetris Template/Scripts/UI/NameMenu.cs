using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Card for changing the player's name, opened from Settings. While typing it tells whether the
// name can be used (checked with the server so two players never share one); Save claims it.
public class NameMenu : MonoBehaviour
{
    private const float CheckDelay = 0.5f;

    public TMP_InputField input;
    public TMP_Text status;
    public Button saveButton;
    [Tooltip("Settings card this one replaces while open.")]
    public GameObject settings;

    public Color okColor = new Color(0.30f, 0.95f, 0.55f);
    public Color errorColor = new Color(1f, 0.38f, 0.45f);
    public Color hintColor = new Color(0.65f, 0.71f, 0.88f);

    private Coroutine checking;
    private int version;          // ignores answers for text that has since changed
    private bool saving;

    // Pencil row in Settings.
    public void Open()
    {
        Managers.Audio.PlayUIClick();
        settings.SetActive(false);
        gameObject.SetActive(true);
        Managers.UI.activePopUp = gameObject;
    }

    public void OnClickBack()
    {
        Managers.Audio.PlayUIClick();
        Back();
    }

    private void Back()
    {
        gameObject.SetActive(false);
        settings.SetActive(true);
        Managers.UI.activePopUp = settings;
    }

    void OnEnable()
    {
        input.characterLimit = CloudScores.NameMax;
        input.onValueChanged.AddListener(OnTyping);
        input.onSubmit.AddListener(OnSubmit);
        saving = false;
        input.SetTextWithoutNotify(CloudScores.PlayerName);
        Show(Localization.Get("name.hint"), hintColor, false);
    }

    void OnDisable()
    {
        input.onValueChanged.RemoveListener(OnTyping);
        input.onSubmit.RemoveListener(OnSubmit);
        if (checking != null)
            StopCoroutine(checking);
        checking = null;
        version++;
    }

    private void OnTyping(string text)
    {
        version++;
        if (checking != null)
            StopCoroutine(checking);
        checking = null;

        string name = CloudScores.NormalizeName(text);
        if (name == CloudScores.PlayerName)
        {
            Show(Localization.Get("name.current"), hintColor, false);
            return;
        }
        CloudScores.NameResult local = CloudScores.LocalCheck(name);
        if (local == CloudScores.NameResult.Ok && !input.textComponent.font.HasCharacters(name.Replace(" ", "")))
            local = CloudScores.NameResult.BadChars; // the pixel font could not draw it on the ranking
        if (local != CloudScores.NameResult.Ok)
        {
            Show(Message(local), errorColor, false);
            return;
        }
        Show(Localization.Get("name.checking"), hintColor, false);
        checking = StartCoroutine(CheckLater(name, version));
    }

    private IEnumerator CheckLater(string name, int asked)
    {
        yield return new WaitForSecondsRealtime(CheckDelay);
        CloudScores.CheckName(name, result =>
        {
            if (this == null || asked != version)
                return;
            bool ok = result == CloudScores.NameResult.Ok;
            Show(ok ? Localization.Get("name.available") : Message(result), ok ? okColor : errorColor, ok);
        });
        checking = null;
    }

    private void OnSubmit(string text)
    {
        if (saveButton.interactable)
            OnClickSave();
    }

    public void OnClickSave()
    {
        if (saving)
            return;
        Managers.Audio.PlayUIClick();
        string name = CloudScores.NormalizeName(input.text);
        saving = true;
        int asked = ++version;
        Show(Localization.Get("name.saving"), hintColor, false);
        CloudScores.SetName(name, result =>
        {
            if (this == null || !isActiveAndEnabled)
                return;
            saving = false;
            if (result == CloudScores.NameResult.Ok)
            {
                Show(Localization.Get("name.saved"), okColor, false);
                StartCoroutine(BackSoon());
            }
            else if (asked == version)
                Show(Message(result), errorColor, false);
        });
    }

    private IEnumerator BackSoon()
    {
        yield return new WaitForSecondsRealtime(0.6f);
        Back();
    }

    private void Show(string text, Color color, bool canSave)
    {
        status.text = text;
        status.color = color;
        saveButton.interactable = canSave && !saving;
    }

    private static string Message(CloudScores.NameResult result)
    {
        switch (result)
        {
            case CloudScores.NameResult.Taken: return Localization.Get("name.taken");
            case CloudScores.NameResult.TooShort: return string.Format(Localization.Get("name.length"), CloudScores.NameMin, CloudScores.NameMax);
            case CloudScores.NameResult.BadChars: return Localization.Get("name.chars");
            case CloudScores.NameResult.Busy: return Localization.Get("name.busy");
            case CloudScores.NameResult.Offline: return Localization.Get("name.offline");
            default: return Localization.Get("name.invalid");
        }
    }
}
