using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Networking;

namespace MonsterSounds;

// Loads real audio files (wav/ogg/mp3/aiff) from disk, same approach
// EventSounds uses for its event sounds. Clips are fetched lazily by
// WalkSoundEmitter each time it plays, so a monster attached before its
// clip finishes loading just stays quiet until it's ready.
internal sealed class SoundLibrary
{
    private readonly Dictionary<string, AudioClip> _clips = new(System.StringComparer.OrdinalIgnoreCase);

    public void Preload(IEnumerable<string> files)
    {
        foreach (var file in files)
            Plugin.Instance.StartCoroutine(Load(file));
    }

    public bool TryGetClip(string file, out AudioClip clip) => _clips.TryGetValue(file, out clip);

    private IEnumerator Load(string file)
    {
        string? path = Plugin.FindFile(file);
        if (path == null)
        {
            Plugin.Log.LogWarning($"Sound file not found: '{file}' (looked in {Plugin.SoundsDir} and {Plugin.PluginDir})");
            yield break;
        }

        using var req = UnityWebRequestMultimedia.GetAudioClip("file://" + path, GetAudioType(file));
        yield return req.SendWebRequest();

        if (req.result != UnityWebRequest.Result.Success)
        {
            Plugin.Log.LogWarning($"Failed to load '{file}': {req.error}");
            yield break;
        }

        var clip = DownloadHandlerAudioClip.GetContent(req);
        clip.name = file;
        _clips[file] = clip;
        Plugin.Log.LogInfo($"Loaded sound '{file}'.");
    }

    public static bool IsAudioFile(string file) => GetAudioType(file) != AudioType.UNKNOWN;

    private static AudioType GetAudioType(string file)
    {
        switch (Path.GetExtension(file).ToLowerInvariant())
        {
            case ".wav": return AudioType.WAV;
            case ".ogg": return AudioType.OGGVORBIS;
            case ".mp3": return AudioType.MPEG;
            case ".aiff":
            case ".aif": return AudioType.AIFF;
            default: return AudioType.UNKNOWN;
        }
    }
}
