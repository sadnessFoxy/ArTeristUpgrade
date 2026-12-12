using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Recovery code card, opened from the name card. "New code" asks the server for a code that
// brings this player (name and best scores) back on another phone; typing a code there and
// pressing Restore takes that player over.
public class RecoveryMenu : MonoBehaviour
{
    public TMP_Text code;
    public Button getButton;
    public TMP_InputField input;
    public Button restoreButton;
    public TMP_Text status;
    [Tooltip("Name card this one replaces while open.")]
    public GameObject back;

    public Color okColor = new Color(0.30f, 0.95f, 0.55f);
    public Color errorColor = new Color(1f, 0.38f, 0.45f);
    public Color hintColor = new Color(0.65f, 0.71f, 0.88f);

    private const string NoCode = "XXXX-XXXX-XXXX";
    private bool busy;

    public void Open()
    {
        Managers.Audio.PlayUIClick();
        back.SetActive(false);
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
        back.SetActive(true);
        Managers.UI.activePopUp = back;
    }

    void OnEnable()
    {
        busy = false;
        code.text = NoCode;
        input.characterLimit = CloudScores.CodeLength + 4;
        input.SetTextWithoutNotify("");
        input.onValueChanged.AddListener(OnTyping);
        Show(Localization.Get("recovery.hint"), hintColor);
        OnTyping("");
    }

    void OnDisable()
    {
        input.onValueChanged.RemoveListener(OnTyping);
    }

    private void OnTyping(string text)
    {
        restoreButton.interactable = !busy && CloudScores.IsCodeWellFormed(text);
        getButton.interactable = !busy;
    }

    public void OnClickGet()
    {
        if (busy)
            return;
        Managers.Audio.PlayUIClick();
        SetBusy(true);
        Show(Localization.Get("recovery.getting"), hintColor);
        CloudScores.GetRecoveryCode(result =>
        {
            if (this == null || !isActiveAndEnabled)
                return;
            SetBusy(false);
            if (string.IsNullOrEmpty(result))
            {
                Show(Localization.Get("recovery.offline"), errorColor);
                return;
            }
            code.text = result;
            GUIUtility.systemCopyBuffer = result;
            Show(Localization.Get("recovery.copied"), okColor);
        });
    }

    public void OnClickRestore()
    {
        if (busy)
            return;
        Managers.Audio.PlayUIClick();
        SetBusy(true);
        Show(Localization.Get("recovery.restoring"), hintColor);
        CloudScores.Restore(input.text, result =>
        {
            if (this == null || !isActiveAndEnabled)
                return;
            SetBusy(false);
            if (result == CloudScores.RestoreResult.Ok)
            {
                Show(string.Format(Localization.Get("recovery.done"), CloudScores.PlayerName), okColor);
                input.SetTextWithoutNotify("");
                OnTyping("");
                StartCoroutine(BackSoon());
            }
            else
                Show(Message(result), errorColor);
        });
    }

    private IEnumerator BackSoon()
    {
        yield return new WaitForSecondsRealtime(1.2f);
        Back();
    }

    private void SetBusy(bool value)
    {
        busy = value;
        OnTyping(input.text);
    }

    private void Show(string text, Color color)
    {
        status.text = text;
        status.color = color;
    }

    private static string Message(CloudScores.RestoreResult result)
    {
        switch (result)
        {
            case CloudScores.RestoreResult.Unknown: return Localization.Get("recovery.unknown");
            case CloudScores.RestoreResult.BadFormat: return Localization.Get("recovery.format");
            case CloudScores.RestoreResult.Busy: return Localization.Get("name.busy");
            default: return Localization.Get("recovery.offline");
        }
    }
}
