using BepInEx.Configuration;

namespace MonsterSounds;

// One line of monsters.txt: which enemy to match and how it should sound.
internal sealed class MonsterRule
{
    // Values of the per-monster Sound setting that aren't a file name.
    public const string DefaultChoice = "Default";
    public const string RadarChoice = "Radar";

    // The clip the Radar choice pings with. Ships in the sounds folder.
    public const string RadarFile = "radar.wav";

    public string NameMatch = "";

    // The rule's on/off switch, bound by Plugin.BindToggles to
    // [Monsters] <NameMatch> in MonsterSounds.cfg. Off means the monster
    // keeps the game's own sounds. Null only before binding, which counts
    // as on.
    public ConfigEntry<bool>? Enabled;
    public bool IsEnabled => Enabled == null || Enabled.Value;

    // The rule's volume slider, bound by Plugin.BindToggles to
    // [Monsters] <NameMatch> Volume, defaulting to the Volume column of
    // monsters.txt. Null only before binding, which means the file's value.
    public ConfigEntry<float>? VolumeSetting;
    public float EffectiveVolume => VolumeSetting == null ? Volume : VolumeSetting.Value;

    // The rule's sound picker, bound by Plugin.BindToggles to
    // [Monsters] <NameMatch> Sound. "Default" plays the files from
    // monsters.txt, "Radar" pings (see WalkSoundEmitter), and anything else
    // is a single file from the sounds folder. Null only before binding,
    // which means Default.
    public ConfigEntry<string>? SoundSetting;

    // One or more files. With several, each play picks one at random (see
    // WalkSoundEmitter.TryPickClip), so a monster can shuffle through a set.
    public string[] SoundFiles = System.Array.Empty<string>();

    public float Volume = 0.35f;
    public float StepDistance = 1.8f;
    public float MinWalkSpeed = 0.4f;
    public float PitchVariation = 0.2f;
    public float MaxHearingDistance = 25f;

    // For log messages: "a.mp3" or "a.mp3, b.mp3".
    public string SoundLabel => string.Join(", ", SoundFiles);

    private string? _resolvedChoice;
    private string[] _activeFiles = System.Array.Empty<string>();

    public bool IsRadar =>
        SoundSetting != null && SoundSetting.Value == RadarChoice;

    // The files to play right now, after the Sound setting is applied. The
    // array is only rebuilt when the setting changes, so callers can compare
    // references to notice a switch.
    public string[] ActiveSoundFiles
    {
        get
        {
            string choice = SoundSetting?.Value ?? DefaultChoice;
            if (choice != _resolvedChoice)
            {
                _resolvedChoice = choice;
                _activeFiles = choice switch
                {
                    DefaultChoice => SoundFiles,
                    RadarChoice => new[] { RadarFile },
                    _ => new[] { choice },
                };
            }
            return _activeFiles;
        }
    }
}
