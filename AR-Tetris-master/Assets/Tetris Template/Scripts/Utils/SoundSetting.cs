using UnityEngine;

// Sound on/off from Settings. The choice is saved and applied as soon as the game starts.
public static class SoundSetting
{
    private const string PrefKey = "ARTetris.Sound";

    public static bool Enabled
    {
        get => PlayerPrefs.GetInt(PrefKey, 1) == 1;
        set
        {
            PlayerPrefs.SetInt(PrefKey, value ? 1 : 0);
            PlayerPrefs.Save();
            AudioListener.volume = value ? 1f : 0f;
        }
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void Apply()
    {
        AudioListener.volume = Enabled ? 1f : 0f;
    }
}
