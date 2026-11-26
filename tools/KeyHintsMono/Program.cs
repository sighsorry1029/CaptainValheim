using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

internal static class Program
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static int _checks;

    // Unity is not running in this host. Player's static animation IDs are not
    // consumed by these compilation checks; bypass only the native hash boundary.
    private static bool AnimationHash(string __0, ref int __result)
    {
        __result = __0.GetHashCode();
        return false;
    }

    private static int Main(string[] args)
    {
        if (args.Length != 4) throw new ArgumentException("Expected CaptainValheim.dll, original Managed directory, BepInEx core, SecondaryAttacks.dll.");
        string[] directories = { args[1], args[2], Path.GetDirectoryName(args[0])!, Path.GetDirectoryName(args[3])! };
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string? path = directories.Select(d => Path.Combine(d, new AssemblyName(e.Name).Name + ".dll")).FirstOrDefault(File.Exists);
            return path == null ? null : Assembly.LoadFrom(path);
        };
        try { Run(args); return 0; }
        catch (Exception e) { System.Console.Error.WriteLine(e); return 1; }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void Run(string[] args)
    {
        Assembly captain = Assembly.LoadFrom(args[0]);
        Assembly secondary = Assembly.LoadFrom(args[3]);
        Type captainPatch = captain.GetType("CaptainValheim.KeyHintsUpdateShieldOnlyPatch", true)!;
        Type secondaryPatch = secondary.GetType("SecondaryAttacks.KeyHintsUpdateSecondaryAttackPatch", true)!;
        MethodInfo target = typeof(KeyHints).GetMethod("UpdateHints", All)!;
        MethodInfo setActive = typeof(GameObject).GetMethod("SetActive", new[] { typeof(bool) })!;
        Harmony nativeBoundary = new("KeyHints.Regression.NativeBoundary");
        Type animator = Assembly.Load("UnityEngine.AnimationModule").GetType("UnityEngine.Animator", true)!;
        nativeBoundary.Patch(animator.GetMethod("StringToHash", All),
            prefix: new HarmonyMethod(typeof(Program), nameof(AnimationHash)));
        var original = PatchProcessor.GetOriginalInstructions(target).ToList();

        // Reproduce the exact old receiver/bool/call matcher against original IL.
        int oldWrites = 0;
        for (int i = 3; i < original.Count; i++)
            if (original[i].Calls(setActive) && original[i - 3].opcode == OpCodes.Ldarg_0 &&
                original[i - 2].opcode == OpCodes.Ldfld && original[i - 2].operand is FieldInfo f &&
                f.DeclaringType == typeof(KeyHints) && f.Name == "m_combatHints") oldWrites++;
        Check(oldWrites == 0, "original 1.0.30 has no direct combat-parent SetActive writes; old expected-nine check fails");
        Check(original.Count(i => i.operand is MethodInfo m && m.Name == "DisableAll") == 2 &&
              original.Count(i => i.operand is MethodInfo m && m.Name == "DisableAllExcept") == 7,
            "original uses two disable-all and seven group-selection calls");

        Harmony captainOwner = new("CaptainValheim.KeyHints.Regression");
        Harmony secondaryOwner = new("SecondaryAttacks.KeyHints.Regression");
        foreach (bool secondaryFirst in new[] { false, true })
        {
            try
            {
                if (secondaryFirst) secondaryOwner.CreateClassProcessor(secondaryPatch).Patch();
                captainOwner.CreateClassProcessor(captainPatch).Patch();
                if (!secondaryFirst) secondaryOwner.CreateClassProcessor(secondaryPatch).Patch();
                Check(captainPatch.GetField("_contractFailure", All)!.GetValue(null) == null,
                    "full patch installation accepts original body in load order " + secondaryFirst);
                var info = Harmony.GetPatchInfo(target);
                Check(info.Transpilers.Count(p => p.owner == captainOwner.Id) == 1 &&
                      info.Postfixes.Count(p => p.owner == secondaryOwner.Id) == 1,
                    "both real mod patches are registered");
                var rewritten = PatchProcessor.GetCurrentInstructions(target).ToList();
                Check(rewritten.Count(i => i.operand is MethodInfo m && m.Name == "FilterCombatHintSelection") == 8 &&
                      rewritten.Count(i => i.operand is MethodInfo m && m.Name == "SuppressCombatHints") == 1,
                    "eight visible/idle selections filtered and native hide gate preserved");
                Check(rewritten.Count(i => i.operand is MethodInfo m && m.Name == "FilterCombatHintVisibility") == 6,
                    "all six child decisions pass through visibility filter");
                secondaryOwner.UnpatchSelf();
                Check(captainPatch.GetField("_contractFailure", All)!.GetValue(null) == null,
                    "removing other postfix recompiles Captain patch successfully");
                secondaryOwner.CreateClassProcessor(secondaryPatch).Patch();
                Check(captainPatch.GetField("_contractFailure", All)!.GetValue(null) == null,
                    "adding other postfix again recompiles successfully");
            }
            finally
            {
                secondaryOwner.UnpatchSelf();
                captainOwner.UnpatchSelf();
            }
        }
        System.Console.WriteLine($"PASS: {_checks} original-game Mono/Harmony patch-chain checks. No Unity UI/gameplay executed.");
    }

    private static void Check(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
        _checks++;
    }
}
