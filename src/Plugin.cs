using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using HarmonyLib;

namespace MonsterSounds;

// Plays real audio files (wav/ogg/mp3/aiff you supply yourself) from any
// number of monsters as they walk, matched by name against monsters.txt.
// Nothing is synthesized or baked in: you drop in your own clip per monster
// (a specific mp3 for the clown's shoes, plus whatever else you want to give
// a sound) and list them in monsters.txt - no rebuild needed.
//
// This runs per-client off each enemy's networked transform, so it works in
// singleplayer, for the host, and for guests - anyone who has the mod hears
// the monsters near them.
[BepInPlugin(MyPluginInfo.PLUGIN_GUID, MyPluginInfo.PLUGIN_NAME, MyPluginInfo.PLUGIN_VERSION)]
public class Plugin : BaseUnityPlugin
{
    internal static Plugin Instance = null!;
    internal static ManualLogSource Log = null!;
    internal static SoundLibrary Sounds = null!;
    internal static MonsterRuleSet Rules = null!;
    internal static string PluginDir = null!;
    internal static string SoundsDir = null!;

    internal static ConfigEntry<bool> Enabled = null!;
    internal static ConfigEntry<float> HearingDistance = null!;
    internal static ConfigEntry<bool> Debug = null!;

    private void Awake()
    {
        Instance = this;
        Log = Logger;

        Enabled = Config.Bind(
            "General", "Enabled", true,
            "Master switch. If false, no custom sounds play and every monster keeps the " +
            "game's own sounds. Each monster also has its own switch under [Monsters].");

        HearingDistance = Config.Bind(
            "General", "HearingDistance", 0f,
            new ConfigDescription(
                "How far away, in meters, you can hear a monster's sound. Applies to every " +
                "monster. 0 keeps each monster's own maxHearingDistance from monsters.txt " +
                "(25-30m for the shipped sounds). Takes effect immediately.",
                new AcceptableValueRange<float>(0f, 200f)));

        Debug = Config.Bind(
            "General", "Debug", true,
            "Log every enemy's name at spawn and each sound played. Turn off once it's working.");

        // sounds/ folder sits next to the plugin DLL, alongside monsters.txt.
        PluginDir = Path.GetDirectoryName(Info.Location)!;
        SoundsDir = Path.Combine(PluginDir, "sounds");
        Directory.CreateDirectory(SoundsDir);

        // Prefer sounds/monsters.txt, but accept one next to the DLL (see
        // FindFile). Only create the example file if neither exists.
        string rulesPath = FindFile("monsters.txt") ?? Path.Combine(SoundsDir, "monsters.txt");
        Rules = MonsterRuleSet.LoadOrCreate(rulesPath);
        Log.LogInfo($"Rules loaded from {rulesPath}");
        BindToggles();

        // Every audio file in the folder is loaded, not just the ones
        // monsters.txt names, so any of them can be picked for any monster
        // from the config mid-game.
        Sounds = new SoundLibrary();
        Sounds.Preload(Rules.AllSoundFiles()
            .Concat(FindFiles("*"))
            .Append(MonsterRule.RadarFile)
            .Distinct(StringComparer.OrdinalIgnoreCase));

        new Harmony(MyPluginInfo.PLUGIN_GUID).PatchAll();
        Log.LogInfo($"{MyPluginInfo.PLUGIN_NAME} {MyPluginInfo.PLUGIN_VERSION} loaded with {Rules.Count} rule(s).");
    }

    // One on/off switch and one volume slider per rule in the [Monsters]
    // section of the .cfg, keyed by the rule's nameMatch, so a monster can be
    // silenced (left with the game's own sounds) or turned up or down from a
    // config manager without editing monsters.txt. The slider defaults to
    // the rule's volume column in monsters.txt. WalkSoundEmitter reads both
    // every frame, so changing them in-game takes effect immediately. Two
    // rules with the same nameMatch share one switch and one slider, which
    // is what a reader of the .cfg would expect.
    //
    // Each rule also gets a Sound picker: Default (the files from
    // monsters.txt), Radar, or any one audio file found in the sounds folder
    // at startup. A saved choice whose file has since been removed falls
    // back to Default.
    private void BindToggles()
    {
        var choices = new List<string> { MonsterRule.DefaultChoice, MonsterRule.RadarChoice };
        choices.AddRange(FindFiles("*").Where(f =>
            !f.Equals(MonsterRule.RadarFile, StringComparison.OrdinalIgnoreCase)));
        var soundChoices = new AcceptableValueList<string>(choices.ToArray());

        foreach (var rule in Rules.All)
        {
            string key = ConfigKey(rule.NameMatch);

            rule.Enabled = Config.Bind(
                "Monsters", key, true,
                $"Play '{rule.SoundLabel}' from monsters matching '{rule.NameMatch}'. " +
                "Set to false to leave them with the game's own sounds.");

            rule.VolumeSetting = Config.Bind(
                "Monsters", key + " Volume", rule.Volume,
                new ConfigDescription(
                    $"Volume of '{rule.SoundLabel}' for monsters matching '{rule.NameMatch}'. " +
                    "0 is silent, 1 is full. Takes effect immediately.",
                    new AcceptableValueRange<float>(0f, 1f)));

            rule.SoundSetting = Config.Bind(
                "Monsters", key + " Sound", MonsterRule.DefaultChoice,
                new ConfigDescription(
                    $"Sound for monsters matching '{rule.NameMatch}'. Default plays " +
                    $"'{rule.SoundLabel}' from monsters.txt. Radar pings from the monster " +
                    "whether or not it is moving, faster the closer it is. Anything else is " +
                    "a file from the sounds folder; add your own there and restart to see " +
                    "it listed. Takes effect immediately.",
                    soundChoices));
        }
    }

    // BepInEx rejects a handful of characters in config keys; swap them out
    // so an odd nameMatch can't stop the plugin from loading.
    private static string ConfigKey(string nameMatch)
    {
        var chars = nameMatch.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if ("=\n\t\\\"'[]".IndexOf(chars[i]) >= 0)
                chars[i] = '_';
        }
        return new string(chars);
    }

    // Mod managers (r2modman / Thunderstore Mod Manager) flatten a package's
    // subfolders on install, so the shipped sounds/ contents can end up next
    // to the DLL instead of inside sounds/. Look in sounds/ first, then
    // beside the DLL, so both a manual install and a manager install work.
    internal static string? FindFile(string name)
    {
        foreach (var dir in new[] { SoundsDir, PluginDir })
        {
            string path = Path.Combine(dir, name);
            if (File.Exists(path))
                return path;
        }
        return null;
    }

    // Wildcard form of FindFile: every audio file whose name matches the
    // pattern ("chef-*.mp3"), searched the same way. Returns bare file names,
    // sorted, so the order in logs is stable. A name found in sounds/
    // shadows the same name beside the DLL.
    internal static string[] FindFiles(string pattern)
    {
        var names = new List<string>();
        foreach (var dir in new[] { SoundsDir, PluginDir })
        {
            if (!Directory.Exists(dir))
                continue;

            foreach (var path in Directory.GetFiles(dir, pattern))
            {
                string name = Path.GetFileName(path);
                if (SoundLibrary.IsAudioFile(name) &&
                    !names.Contains(name, StringComparer.OrdinalIgnoreCase))
                    names.Add(name);
            }
        }
        names.Sort(StringComparer.OrdinalIgnoreCase);
        return names.ToArray();
    }
}
