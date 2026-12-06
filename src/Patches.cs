using HarmonyLib;

namespace MonsterSounds;

// We identify enemies by EnemyParent.enemyName rather than hard-coded
// component types, so monsters.txt can target anything without a code
// change. When Debug is on, every enemy's name is logged once at setup so
// you can read the log and tune your rules' nameMatch values.
//
// NOTE: the R.E.P.O. reference assemblies we build against are publicized
// (every field looks public), but in the shipped game these fields are
// private, so touching them directly throws FieldAccessException at
// runtime. Harmony's `___name` parameter injection reads private fields
// safely.
[HarmonyPatch(typeof(EnemyParent), "Setup")]
internal static class EnemyParentSetupPatch
{
    private static void Postfix(string ___enemyName, Enemy ___Enemy)
    {
        string name = ___enemyName ?? "";

        if (Plugin.Debug.Value)
            Plugin.Log.LogInfo($"Enemy setup: '{name}'");

        var rule = Plugin.Rules.Match(name);
        if (rule == null)
            return;

        if (___Enemy == null)
        {
            Plugin.Log.LogWarning($"'{name}' matched '{rule.NameMatch}' but its Enemy reference was null; no sound attached.");
            return;
        }

        var go = ___Enemy.gameObject;
        if (go.GetComponent<WalkSoundEmitter>() != null)
            return;

        // Attached even when the rule is switched off in the .cfg, so turning
        // it on mid-game picks up monsters that are already spawned.
        var emitter = go.AddComponent<WalkSoundEmitter>();
        emitter.Init(___Enemy, name, rule);
        string state = rule.IsEnabled ? "" : " (switched off in config)";
        Plugin.Log.LogInfo($"Attached '{rule.SoundLabel}' to '{name}' (matched '{rule.NameMatch}'){state}.");
    }
}
