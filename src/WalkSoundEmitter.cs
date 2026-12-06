using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace MonsterSounds;

// One of these is attached per matched enemy (see Patches). It watches the
// enemy's position each frame and plays its configured sound every
// StepDistance meters of horizontal travel, so cadence naturally tracks
// walking speed. A play is skipped while the previous one is still audible,
// which keeps long clips from stacking on top of themselves.
internal sealed class WalkSoundEmitter : MonoBehaviour
{
    // A single-frame move larger than this is a teleport/warp, not a step -
    // skip it so long-range blinks don't fire a burst of sounds.
    private const float TeleportStep = 1.5f;

    // Radar mode: seconds between pings when the monster is right on top of
    // you, and when it is at the edge of hearing range.
    private const float RadarIntervalNear = 0.4f;
    private const float RadarIntervalFar = 2.2f;

    private static AudioListener? _listener;

    // CenterTransform is read via reflection so we never trip
    // FieldAccessException on the shipped (private-field) build.
    private static readonly FieldInfo? CenterField = AccessTools.Field(typeof(Enemy), "CenterTransform");

    private string _name = "";
    private MonsterRule _rule = null!;
    private Transform _follow = null!;
    private AudioSource _source = null!;
    private Vector3 _lastPos;
    private float _maxDistance;
    private float _distance;
    private int _playCount;
    private int _lastClipIndex = -1;
    private string[]? _activeFiles;
    private float _radarTimer;
    private readonly System.Collections.Generic.List<int> _candidates = new();
    private bool _ready;

    // Called by the Harmony patch right after it adds the component.
    public void Init(Enemy enemy, string name, MonsterRule rule)
    {
        _name = name;
        _rule = rule;

        // Prefer the enemy's CenterTransform (it tracks the moving body);
        // fall back to the enemy's own transform if that's not available.
        Transform? center = CenterField?.GetValue(enemy) as Transform;
        _follow = center != null ? center : enemy.transform;

        var go = new GameObject("MonsterSounds_Audio");
        go.transform.SetParent(_follow, worldPositionStays: false);
        go.transform.localPosition = Vector3.zero;

        _source = go.AddComponent<AudioSource>();
        _source.playOnAwake = false;
        _source.spatialBlend = 1f;              // fully 3D / positional
        _source.dopplerLevel = 0f;              // chasing shouldn't pitch-bend
        _source.rolloffMode = AudioRolloffMode.Linear;
        _source.minDistance = 1.5f;
        ApplyHearingDistance();

        _lastPos = _follow.position;
        _ready = true;

        if (Plugin.Debug.Value)
            Plugin.Log.LogInfo($"WalkSoundEmitter ready for '{_name}' -> '{_rule.SoundLabel}', tracking '{_follow.name}'.");
    }

    private void Update()
    {
        if (!_ready)
            return;

        if (_follow == null)
            return;

        ApplyHearingDistance();
        _source.volume = _rule.EffectiveVolume;

        // Switched off in the .cfg (master switch or this monster's own):
        // play nothing and let the game's own sounds stand. Also cut off a
        // long clip mid-play so flipping the switch is immediate. Position
        // tracking pauses too; on re-enable the first frame's jump reads as
        // a teleport and just resets the step counter.
        if (!Plugin.Enabled.Value || !_rule.IsEnabled)
        {
            if (_source.isPlaying)
                _source.Stop();
            return;
        }

        // A different sound picked in the .cfg: cut the old one off so the
        // change is heard right away.
        var files = _rule.ActiveSoundFiles;
        if (!ReferenceEquals(files, _activeFiles))
        {
            _activeFiles = files;
            _lastClipIndex = -1;
            _radarTimer = 0f;
            _playCount = 0;
            _source.Stop();
        }

        if (_rule.IsRadar)
        {
            RadarTick();
            return;
        }

        Vector3 pos = _follow.position;
        Vector3 delta = pos - _lastPos;
        _lastPos = pos;

        // Horizontal movement only - falling or being lifted shouldn't trigger it.
        float horiz = new Vector2(delta.x, delta.z).magnitude;

        if (horiz > TeleportStep)
        {
            _distance = 0f; // warped; don't count the jump
            return;
        }

        float speed = horiz / Mathf.Max(Time.deltaTime, 1e-4f);
        if (speed < _rule.MinWalkSpeed)
            return;

        _distance += horiz;
        while (_distance >= _rule.StepDistance)
        {
            _distance -= _rule.StepDistance;
            PlayStep();
        }
    }

    // [General] HearingDistance in the .cfg overrides every rule's own
    // maxHearingDistance when set above 0. Read each frame so a change from
    // an in-game config manager is heard right away, but only pushed to the
    // AudioSource when it actually differs. The near limit shrinks with it
    // so a tiny range still fades instead of cutting off.
    private void ApplyHearingDistance()
    {
        float global = Plugin.HearingDistance.Value;
        float max = global > 0f ? global : _rule.MaxHearingDistance;
        if (max == _maxDistance)
            return;

        _maxDistance = max;
        _source.maxDistance = max;
        _source.minDistance = Mathf.Min(1.5f, max * 0.5f);
    }

    // Radar mode ignores walking entirely: the monster pings on a timer,
    // standing still or not, and the gap between pings shrinks as it gets
    // closer to you. Out of hearing range it stays silent.
    private void RadarTick()
    {
        _radarTimer -= Time.deltaTime;
        if (_radarTimer > 0f)
            return;

        if (_listener == null)
            _listener = FindObjectOfType<AudioListener>();
        if (_listener == null || !Plugin.Sounds.TryGetClip(MonsterRule.RadarFile, out var clip))
        {
            _radarTimer = 0.5f; // nothing to ping with yet; look again shortly
            return;
        }

        float distance = Vector3.Distance(_listener.transform.position, _follow.position);
        if (distance > _maxDistance)
        {
            _radarTimer = 0.25f;
            return;
        }

        _radarTimer = Mathf.Lerp(RadarIntervalNear, RadarIntervalFar, distance / _maxDistance);
        _source.pitch = 1f;
        _source.PlayOneShot(clip);

        if (Plugin.Debug.Value && _playCount < 5)
        {
            _playCount++;
            Plugin.Log.LogInfo($"radar ping ({_name}) at {distance:0.0}m");
        }
    }

    private void PlayStep()
    {
        if (!TryPickClip(out var clip, out var file))
            return; // not loaded (yet), or missing - stay quiet rather than error

        // Don't stack a new play on top of one still going. A short clip (a
        // squeak, a single step) finishes long before the next step boundary
        // and never hits this, but a long one - an ambient cry, a stretch of
        // footsteps - would otherwise pile up dozens of overlapping copies.
        // Skipping instead means a long clip plays through and restarts at
        // the next step boundary, so it reads as a loop that stops when the
        // monster does.
        if (_source.isPlaying)
            return;

        // Volume lives on the AudioSource rather than the PlayOneShot scale
        // so a slider change in the .cfg is heard mid-clip, not just on the
        // next play (Update keeps it current).
        float wobble = _rule.PitchVariation;
        _source.pitch = 1f + Random.Range(-wobble, wobble);
        _source.PlayOneShot(clip);

        if (Plugin.Debug.Value && _playCount < 5)
        {
            _playCount++;
            Plugin.Log.LogInfo($"played '{file}' ({_name})");
        }
    }

    // A rule with one file always plays that file. With several, each play
    // picks one at random, never the same one twice in a row, so a set of
    // three clips shuffles rather than stutters. Files that haven't loaded
    // (or are missing) are skipped, so a set plays whatever it can.
    private bool TryPickClip(out AudioClip clip, out string file)
    {
        var files = _rule.ActiveSoundFiles;
        if (files.Length == 1)
        {
            file = files[0];
            return Plugin.Sounds.TryGetClip(file, out clip);
        }

        // Collect every loaded file except the one we just played, then pick
        // uniformly from those. If the last one is the only clip loaded so
        // far, play it again rather than go silent.
        _candidates.Clear();
        for (int i = 0; i < files.Length; i++)
        {
            if (i != _lastClipIndex && Plugin.Sounds.TryGetClip(files[i], out _))
                _candidates.Add(i);
        }

        int index;
        if (_candidates.Count > 0)
            index = _candidates[Random.Range(0, _candidates.Count)];
        else if (_lastClipIndex >= 0 && Plugin.Sounds.TryGetClip(files[_lastClipIndex], out _))
            index = _lastClipIndex;
        else
        {
            clip = null!;
            file = "";
            return false;
        }

        _lastClipIndex = index;
        file = files[index];
        return Plugin.Sounds.TryGetClip(file, out clip);
    }

    private void OnDestroy()
    {
        if (_source != null)
            Destroy(_source.gameObject);
    }
}
