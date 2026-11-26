using System.Reflection;
using System.Runtime.CompilerServices;
using System.Collections;
using Mono.Cecil;
using Mono.Cecil.Cil;

// The visibility helper runs against original managed types without constructing
// Unity objects. Instruction rewriting below runs the real transpiler on original
// IL projected into Harmony instructions, without executing the resulting IL or
// installing any Unity/Mono patch.
internal static class KeyHintPolicyTests
{
    private const BindingFlags All = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
    private static readonly string[] VisibilityFields =
    [
        "m_bowDrawGP", "m_bowDrawKB", "m_primaryAttackGP",
        "m_primaryAttackKB", "m_secondaryAttackGP", "m_secondaryAttackKB"
    ];

    internal static int Run(Assembly game, Assembly mod)
    {
        int assertions = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Key hint policy: " + message);
            assertions++;
        }

        Type runtime = mod.GetType("CaptainValheim.ShieldOnlyKeyHintSystem", true)!;
        Type hintsType = game.GetType("KeyHints", true)!;
        Type stateType = runtime.GetNestedType("ShieldHintState", All)!;
        object owner = RuntimeHelpers.GetUninitializedObject(hintsType);
        object otherOwner = RuntimeHelpers.GetUninitializedObject(hintsType);
        FieldInfo preparedOwner = runtime.GetField("_preparedOwner", All)!;
        FieldInfo preparedState = runtime.GetField("_preparedState", All)!;
        FieldInfo preparedVisible = runtime.GetField("_preparedVisible", All)!;
        MethodInfo filter = runtime.GetMethod("FilterCombatHintVisibility", All)!;
        MethodInfo selection = runtime.GetMethod("FilterCombatHintSelection", All)!;
        FieldInfo combatField = hintsType.GetField("m_combatHints")!;
        object combat = RuntimeHelpers.GetUninitializedObject(combatField.FieldType);
        object otherGroup = RuntimeHelpers.GetUninitializedObject(combatField.FieldType);
        combatField.SetValue(owner, combat);
        object? savedOwner = preparedOwner.GetValue(null);
        object? savedState = preparedState.GetValue(null);
        object? savedVisible = preparedVisible.GetValue(null);

        object State(bool mixed) => stateType.GetConstructors(All).Single(c => !c.IsStatic && c.GetParameters().Length == 9).Invoke(
            new object[] { "English", false, mixed, true, !mixed, !mixed, "LMB", "RMB", "MMB" });
        bool Filter(bool vanilla, object hints, bool group) =>
            (bool)filter.Invoke(null, new object[] { vanilla, hints, group })!;
        object? Select(object? selected, object hints) => selection.Invoke(null, [selected, hints]);

        try
        {
            preparedOwner.SetValue(null, owner);
            preparedState.SetValue(null, State(false));
            preparedVisible.SetValue(null, false);
            foreach (bool group in new[] { false, true })
            foreach (bool vanilla in new[] { false, true })
                Check(Filter(vanilla, owner, group) == vanilla,
                    $"hidden/unprepared policy preserves vanilla={vanilla}, group={group}");

            preparedVisible.SetValue(null, true);
            foreach (bool group in new[] { false, true })
            foreach (bool vanilla in new[] { false, true })
                Check(Filter(vanilla, otherOwner, group) == vanilla,
                    $"another KeyHints owner preserves vanilla={vanilla}, group={group}");

            foreach (bool vanilla in new[] { false, true })
            {
                Check(Filter(vanilla, owner, true), "shield-only keeps combat parent active without toggling");
                Check(!Filter(vanilla, owner, false), "shield-only suppresses native weapon child before SetActive");
            }

            preparedState.SetValue(null, State(true));
            foreach (bool vanilla in new[] { false, true })
            {
                Check(Filter(vanilla, owner, true), "mixed equipment keeps parent visible for the extra chord");
                Check(Filter(vanilla, owner, false) == vanilla, "mixed equipment preserves each vanilla weapon child decision");
            }

            preparedVisible.SetValue(null, false);
            foreach (bool group in new[] { false, true })
            foreach (bool vanilla in new[] { false, true })
                Check(Filter(vanilla, owner, group) == vanilla,
                    $"hiding inventory/menu/dead policy stops the previous override: vanilla={vanilla}, group={group}");

            Check(Select(null, owner) == null && ReferenceEquals(Select(otherGroup, owner), otherGroup),
                "hidden policy preserves original group selection");
            preparedVisible.SetValue(null, true);
            Check(Select(null, otherOwner) == null && (bool)preparedVisible.GetValue(null)!,
                "another owner's update cannot select this owner's combat group or clear its policy");
            Check(ReferenceEquals(Select(null, owner), combat), "visible shield hints select combat for original DisableAll branch");
            Check(ReferenceEquals(Select(combat, owner), combat), "original combat selection is preserved");
            Check(ReferenceEquals(Select(otherGroup, owner), otherGroup) && !(bool)preparedVisible.GetValue(null)!,
                "inventory/build/radial and other selected groups win and cancel the prepared custom hints");
            Check(Select(null, owner) == null, "later selection cannot revive a canceled prepared update");
            preparedVisible.SetValue(null, true);
            runtime.GetMethod("SuppressCombatHints", All)!.Invoke(null, [otherOwner]);
            Check((bool)preparedVisible.GetValue(null)!, "another owner's native hide gate does not cancel this update");
            runtime.GetMethod("SuppressCombatHints", All)!.Invoke(null, [owner]);
            Check(!(bool)preparedVisible.GetValue(null)! && Select(null, owner) == null,
                "native early hide/return overrides a previously prepared visible policy");
            Check(Filter(true, owner, false) && !Filter(false, owner, true),
                "native early hide gate also restores unmodified vanilla child and parent decisions");
        }
        finally
        {
            preparedOwner.SetValue(null, savedOwner);
            preparedState.SetValue(null, savedState);
            preparedVisible.SetValue(null, savedVisible);
        }

        assertions += CheckRewrite(game, mod);
        return assertions;
    }

    private static int CheckRewrite(Assembly game, Assembly mod)
    {
        int assertions = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Key hint rewrite: " + message);
            assertions++;
        }

        Type patch = mod.GetType("CaptainValheim.KeyHintsUpdateShieldOnlyPatch", true)!;
        MethodInfo transpiler = patch.GetMethod("Transpiler", All)!;
        MethodInfo checkedRewrite = patch.GetMethod("RewriteInstructions", All)!;
        FieldInfo failure = patch.GetField("_contractFailure", All)!;
        Type instructionType = transpiler.GetParameters()[0].ParameterType.GetGenericArguments().Single();
        Type listType = typeof(List<>).MakeGenericType(instructionType);
        FieldInfo opcodeField = instructionType.GetField("opcode")!;
        FieldInfo operandField = instructionType.GetField("operand")!;
        FieldInfo labelsField = instructionType.GetField("labels")!;
        FieldInfo blocksField = instructionType.GetField("blocks")!;
        Type hintsType = game.GetType("KeyHints", true)!;
        MethodInfo setActive = hintsType.GetField("m_combatHints")!.FieldType.GetMethod("SetActive", [typeof(bool)])!;
        MethodInfo disableAll = hintsType.GetMethod("DisableAll", All)!;
        MethodInfo disableExcept = hintsType.GetMethod("DisableAllExcept", All)!;
        var opcodes = typeof(System.Reflection.Emit.OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(System.Reflection.Emit.OpCode))
            .Select(f => (System.Reflection.Emit.OpCode)f.GetValue(null)!).ToDictionary(o => o.Value);
        using var gameDefinition = AssemblyDefinition.ReadAssembly(game.Location);
        var source = gameDefinition.MainModule.GetType("KeyHints").Methods.Single(m => m.Name == "UpdateHints").Body.Instructions;
        // Emit.Label identity is its index, not its generator. Use one generator
        // for original and synthetic labels so mutation tests cannot accidentally
        // reuse a valid original branch destination's label value.
        var generator = new System.Reflection.Emit.DynamicMethod("KeyHintLabelsOnly", typeof(void), Type.EmptyTypes).GetILGenerator();

        object New(System.Reflection.Emit.OpCode opcode, object? operand = null) => Activator.CreateInstance(instructionType, opcode, operand)!;
        IList Project()
        {
            IList instructions = (IList)Activator.CreateInstance(listType)!;
            var branchLabels = source.SelectMany(i => i.Operand switch
                {
                    Instruction target => new[] { target },
                    Instruction[] targets => targets,
                    _ => Array.Empty<Instruction>()
                }).Distinct().ToDictionary(i => i, _ => generator.DefineLabel());
            foreach (Instruction original in source)
            {
                object? operand = original.Operand;
                if (operand is FieldReference field && field.DeclaringType.FullName == "KeyHints")
                    operand = hintsType.GetField(field.Name, All)!;
                else if (operand is MethodReference method && method.DeclaringType.FullName == "KeyHints")
                    operand = hintsType.GetMethods(All).Single(m => m.Name == method.Name && m.GetParameters().Length == method.Parameters.Count);
                else if (IsSetActive(original))
                    operand = setActive;
                else if (operand is Instruction target)
                    operand = branchLabels[target];
                else if (operand is Instruction[] targets)
                    operand = targets.Select(target => branchLabels[target]).ToArray();
                object projectedInstruction = New(opcodes[original.OpCode.Value], operand);
                if (branchLabels.TryGetValue(original, out var label))
                    ((IList)labelsField.GetValue(projectedInstruction)!).Add(label);
                instructions.Add(projectedInstruction);
            }
            return instructions;
        }
        object[] Rewrite(IList instructions, bool wrapper = false) =>
            ((IEnumerable)(wrapper ? transpiler : checkedRewrite).Invoke(null, [instructions])!).Cast<object>().ToArray();
        System.Reflection.Emit.OpCode Opcode(object instruction) => (System.Reflection.Emit.OpCode)opcodeField.GetValue(instruction)!;
        object? Operand(object instruction) => operandField.GetValue(instruction);
        IList Labels(object instruction) => (IList)labelsField.GetValue(instruction)!;
        IList Blocks(object instruction) => (IList)blocksField.GetValue(instruction)!;

        IList projected = Project();
        object[] originalInstructions = projected.Cast<object>().ToArray();
        var sites = new Dictionary<int, (string Kind, System.Reflection.Emit.Label Label)>();
        Check(source.Select((instruction, index) => (instruction, index)).Where(pair => pair.instruction.Operand is Instruction)
                .All(pair => Operand(originalInstructions[pair.index]) is System.Reflection.Emit.Label label &&
                    Labels(originalInstructions[source.IndexOf((Instruction)pair.instruction.Operand)]).Contains(label)),
            "all original branch operands resolve to Emit.Labels on their actual target instructions");
        for (int index = 0; index < originalInstructions.Length; index++)
        {
            string? kind = Equals(Operand(originalInstructions[index]), disableAll) ?
                (source[index + 1].OpCode == OpCodes.Ret ? "hidden" : "all") :
                Equals(Operand(originalInstructions[index]), disableExcept) ? "selection" :
                index >= 3 && Equals(Operand(originalInstructions[index]), setActive) &&
                Operand(originalInstructions[index - 2]) is FieldInfo field && VisibilityFields.Contains(field.Name) ? "child" : null;
            if (kind == null) continue;
            var label = generator.DefineLabel();
            Labels(originalInstructions[index]).Add(label);
            sites.Add(index, (kind, label));
        }
        Check(sites.Values.Count(s => s.Kind == "all") == 1 && sites.Values.Count(s => s.Kind == "hidden") == 1 &&
              sites.Values.Count(s => s.Kind == "selection") == 7 && sites.Values.Count(s => s.Kind == "child") == 6,
            "original has native hide gate, idle selection, seven selected groups and six child writes");
        object[] rewritten = Rewrite(projected, wrapper: true);
        Check(rewritten.Length == originalInstructions.Length + 37, "exactly 37 instructions inserted across all 15 visibility sites");
        int output = 0;
        for (int index = 0; index < originalInstructions.Length; index++)
        {
            if (sites.TryGetValue(index, out var site))
            {
                int extra = site.Kind is "selection" or "hidden" ? 2 : 3;
                Check(Opcode(rewritten[output]) == (site.Kind == "all" ? System.Reflection.Emit.OpCodes.Ldnull : System.Reflection.Emit.OpCodes.Ldarg_0) &&
                      (site.Kind is "selection" or "hidden" || Opcode(rewritten[output + 1]) ==
                          (site.Kind == "all" ? System.Reflection.Emit.OpCodes.Ldarg_0 : System.Reflection.Emit.OpCodes.Ldc_I4_0)) &&
                      Opcode(rewritten[output + extra - 1]) == System.Reflection.Emit.OpCodes.Call &&
                      Operand(rewritten[output + extra - 1]) is MethodInfo method && method.Name ==
                          (site.Kind == "child" ? "FilterCombatHintVisibility" :
                              site.Kind == "hidden" ? "SuppressCombatHints" : "FilterCombatHintSelection"),
                    "correct argument/filter insertion for " + site.Kind + " at original offset " + source[index].Offset);
                Check(Labels(rewritten[output]).Contains(site.Label) && !Labels(originalInstructions[index]).Contains(site.Label),
                    "branch label moved before filter at original offset " + source[index].Offset);
                output += extra;
                if (site.Kind == "all")
                {
                    Check(Equals(Operand(rewritten[output]), disableExcept) && Equals(Operand(originalInstructions[index]), disableAll) &&
                          Labels(rewritten[output]).Count == 0,
                        "DisableAll redirects only the output call and does not duplicate its moved label");
                    output++;
                    continue;
                }
            }
            if (!ReferenceEquals(rewritten[output++], originalInstructions[index]))
                throw new Exception("Key hint rewrite changed original instruction identity/order at " + index);
        }
        Check(output == rewritten.Length, "all unrelated original instructions retained in their original order");
        Check(rewritten.Select(Operand).OfType<System.Reflection.Emit.Label>()
                .All(label => rewritten.Count(instruction => Labels(instruction).Contains(label)) == 1),
            "every original branch still has exactly one destination after insertion and label movement");

        var invalidCases = new List<(IList Input, string Name)> { ((IList)Activator.CreateInstance(listType)!, "missing sites") };
        IList extraGroup = Project();
        extraGroup.Add(New(System.Reflection.Emit.OpCodes.Ldarg_0));
        extraGroup.Add(New(System.Reflection.Emit.OpCodes.Ldnull));
        extraGroup.Add(New(System.Reflection.Emit.OpCodes.Call, disableExcept));
        invalidCases.Add((extraGroup, "extra selected-group call"));
        IList missingAll = Project();
        missingAll.RemoveAt(sites.First(s => s.Value.Kind == "all").Key);
        invalidCases.Add((missingAll, "missing disable-all call"));
        int childSite = sites.First(s => s.Value.Kind == "child").Key;
        IList badChild = Project();
        badChild[childSite - 1] = New(System.Reflection.Emit.OpCodes.Ldnull);
        invalidCases.Add((badChild, "child argument is no longer a bool load"));
        IList badReceiver = Project();
        badReceiver[childSite - 3] = New(System.Reflection.Emit.OpCodes.Ldarg_1);
        invalidCases.Add((badReceiver, "child receiver is no longer this KeyHints"));
        int ordinarySelection = sites.First(s => s.Value.Kind == "selection" &&
            source[s.Key - 3].OpCode == OpCodes.Ldarg_0).Key;
        IList badGroupReceiver = Project();
        badGroupReceiver[ordinarySelection - 3] = New(System.Reflection.Emit.OpCodes.Ldnull);
        invalidCases.Add((badGroupReceiver, "selected-group receiver is no longer this KeyHints"));
        IList badGroupField = Project();
        operandField.SetValue(badGroupField[ordinarySelection - 1], hintsType.GetField("m_primaryAttackKB"));
        invalidCases.Add((badGroupField, "selected group is an unsupported child field"));
        int inventorySelection = sites.First(s => s.Value.Kind == "selection").Key;
        IList badInventoryBranch = Project();
        operandField.SetValue(badInventoryBranch[inventorySelection - 6], generator.DefineLabel());
        invalidCases.Add((badInventoryBranch, "inventory ternary no longer branches to the selected-field receiver"));
        IList directParent = Project();
        directParent.Add(New(System.Reflection.Emit.OpCodes.Ldarg_0));
        directParent.Add(New(System.Reflection.Emit.OpCodes.Ldfld, hintsType.GetField("m_combatHints")));
        directParent.Add(New(System.Reflection.Emit.OpCodes.Ldc_I4_0));
        directParent.Add(New(System.Reflection.Emit.OpCodes.Callvirt, setActive));
        invalidCases.Add((directParent, "unexpected direct combat-parent visibility write"));
        IList boundary = Project();
        Type blockType = blocksField.FieldType.GetGenericArguments().Single();
        Type blockKind = blockType.GetField("blockType")!.FieldType;
        Blocks(boundary[childSite]!).Add(Activator.CreateInstance(blockType, Enum.Parse(blockKind, "BeginExceptionBlock"), null)!);
        invalidCases.Add((boundary, "exception boundary at insertion site"));
        foreach (var invalid in invalidCases)
        {
            foreach (object instruction in invalid.Input)
                if (Equals(Operand(instruction), setActive) || Equals(Operand(instruction), disableAll) || Equals(Operand(instruction), disableExcept))
                    Labels(instruction).Add(generator.DefineLabel());
            var snapshots = invalid.Input.Cast<object>().Select(i => (Instruction: i, Opcode: Opcode(i), Operand: Operand(i),
                Labels: Labels(i).Cast<object>().ToArray(), Blocks: Blocks(i).Cast<object>().ToArray())).ToArray();
            bool rejected = false;
            try { Rewrite(invalid.Input); }
            catch (TargetInvocationException exception) when (exception.InnerException is InvalidOperationException) { rejected = true; }
            Check(rejected, invalid.Name + " is rejected without a partial returned rewrite");
            Check(snapshots.All(s => Opcode(s.Instruction) == s.Opcode && Equals(Operand(s.Instruction), s.Operand) &&
                      Labels(s.Instruction).Cast<object>().SequenceEqual(s.Labels) && Blocks(s.Instruction).Cast<object>().SequenceEqual(s.Blocks)),
                invalid.Name + " leaves the input operands, labels and exception boundaries untouched");
            object? savedFailure = failure.GetValue(null);
            try
            {
                object[] fallback = Rewrite(invalid.Input, wrapper: true);
                Check(fallback.SequenceEqual(invalid.Input.Cast<object>()) && failure.GetValue(null) is string { Length: > 0 },
                    invalid.Name + " returns vanilla instructions and disables only custom key hints");
            }
            finally { failure.SetValue(null, savedFailure); }
        }
        return assertions;
    }

    internal static int CheckContract(AssemblyDefinition mod, ModuleDefinition game)
    {
        int assertions = 0;
        void Check(bool condition, string message)
        {
            if (!condition) throw new Exception("Key hint contract: " + message);
            assertions++;
        }

        TypeDefinition hints = game.GetType("KeyHints");
        MethodDefinition original = hints.Methods.Single(m => m.Name == "UpdateHints");
        var originalIl = original.Body.Instructions.Where(i => i.OpCode.Code != Code.Nop).ToArray();
        var counts = VisibilityFields.ToDictionary(name => name, _ => 0);
        for (int index = 0; index < originalIl.Length; index++)
        {
            if (originalIl[index].OpCode.Code != Code.Ldfld ||
                originalIl[index].Operand is not FieldReference field ||
                field.DeclaringType.FullName != "KeyHints" || !counts.ContainsKey(field.Name))
                continue;

            counts[field.Name]++;
            Check(index > 0 && index + 2 < originalIl.Length && originalIl[index - 1].OpCode.Code == Code.Ldarg_0 &&
                  IsBoolLoad(originalIl[index + 1], original) && IsSetActive(originalIl[index + 2]),
                "original field receiver/single bool load/SetActive shape: " + field.Name);
        }
        foreach (var count in counts)
            Check(count.Value == 1, "original per-field coverage: " + count.Key);
        Check(counts.Values.Sum() == 6, "all six original child visibility writes are covered");
        Check(Calls(original).Count(m => m.DeclaringType.FullName == "KeyHints" && m.Name == "DisableAllExcept") == 7 &&
              Calls(original).Count(m => m.DeclaringType.FullName == "KeyHints" && m.Name == "DisableAll") == 2,
            "original group visibility uses seven selected-group calls and two disable-all calls");
        MethodDefinition disableAll = hints.Methods.Single(m => m.Name == "DisableAll");
        Check(Calls(disableAll).Count(m => m.DeclaringType.FullName == "KeyHints" && m.Name == "DisableAllExcept") == 1 &&
              disableAll.Body.Instructions.Any(i => i.OpCode == OpCodes.Ldnull),
            "original DisableAll delegates to DisableAllExcept(null)");
        MethodDefinition disableExcept = hints.Methods.Single(m => m.Name == "DisableAllExcept");
        Instruction[] groupIl = disableExcept.Body.Instructions.Where(i => i.OpCode != OpCodes.Nop).ToArray();
        var groupFields = new[] { "m_buildHints", "m_buildUIHints", "m_combatHints", "m_inventoryHints",
            "m_inventoryWithContainerHints", "m_fishingHints", "m_barberHints", "m_radialHints" };
        var groupLoads = groupIl.Where(i => i.OpCode == OpCodes.Ldfld && i.Operand is FieldReference f && f.DeclaringType.FullName == "KeyHints").ToArray();
        Check(groupLoads.Select(i => ((FieldReference)i.Operand).Name).SequenceEqual(groupFields),
            "group helper covers the eight original sibling groups exactly once");
        var localCalls = Calls(disableExcept).Where(m => m.DeclaringType.FullName == "KeyHints").ToArray();
        Check(localCalls.Length == 8 && localCalls.Select(m => m.FullName).Distinct().Count() == 1,
            "all sibling groups use the same selected-group exclusion helper");
        MethodDefinition exclude = localCalls[0].Resolve();
        foreach (Instruction load in groupLoads)
        {
            int index = Array.IndexOf(groupIl, load);
            Check(index > 0 && groupIl[index - 1].OpCode == OpCodes.Ldarg_0 &&
                  groupIl[index + 1].OpCode.Code is Code.Ldloca or Code.Ldloca_S &&
                  groupIl[index + 2].Operand is MethodReference m && m.FullName == exclude.FullName,
                "each sibling passes its receiver and the shared selection to the exclusion helper: " + ((FieldReference)load.Operand).Name);
        }
        Instruction[] excludeIl = exclude.Body.Instructions.Where(i => i.OpCode != OpCodes.Nop).ToArray();
        Check(exclude.IsStatic && excludeIl.Length == 9 && excludeIl[0].OpCode == OpCodes.Ldarg_0 &&
              excludeIl[1].OpCode == OpCodes.Ldarg_1 && excludeIl[2].Operand is FieldReference selected && selected.Name == "selected" &&
              excludeIl[3].Operand is MethodReference inequality && inequality.Name == "op_Inequality" && inequality.DeclaringType.FullName == "UnityEngine.Object" &&
              excludeIl[4].OpCode.Code is Code.Brfalse or Code.Brfalse_S && ReferenceEquals(excludeIl[4].Operand, excludeIl[8]) &&
              excludeIl[5].OpCode == OpCodes.Ldarg_0 && excludeIl[6].OpCode == OpCodes.Ldc_I4_0 && IsSetActive(excludeIl[7]) &&
              excludeIl[8].OpCode == OpCodes.Ret,
            "selected sibling bypasses SetActive(false), avoiding a same-frame disable/enable cycle");
        int activate = Array.FindIndex(groupIl, IsSetActive);
        Check(groupIl.Count(IsSetActive) == 1 && activate >= 2 && groupIl[activate - 1].OpCode == OpCodes.Ldc_I4_1 &&
              groupIl[activate - 2].Operand is FieldReference activateField && activateField.Name == "selected" &&
              groupIl.Take(activate).Any(i => i.OpCode.Code is Code.Brfalse or Code.Brfalse_S &&
                  i.Operand is Instruction target && target.Offset > groupIl[activate].Offset),
            "group helper enables only the non-null selected group after excluding all siblings");
        Check(original.Body.ExceptionHandlers.Count == 0, "original target has no exception boundary moved by insertion");

        TypeDefinition runtime = mod.MainModule.GetType("CaptainValheim.ShieldOnlyKeyHintSystem");
        TypeDefinition patch = mod.MainModule.GetType("CaptainValheim.KeyHintsUpdateShieldOnlyPatch");
        MethodDefinition filter = runtime.Methods.Single(m => m.Name == "FilterCombatHintVisibility");
        Check(filter.IsStatic && filter.ReturnType.FullName == "System.Boolean" &&
              filter.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(
                  new[] { "System.Boolean", "KeyHints", "System.Boolean" }),
            "filter consumes bool/owner/group and returns bool, leaving SetActive receiver untouched");
        Check(!Calls(filter).Any(m => m.DeclaringType.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal)),
            "prepared visibility filter never invokes native Unity methods");
        MethodDefinition selection = runtime.Methods.Single(m => m.Name == "FilterCombatHintSelection");
        Check(selection.IsStatic && selection.ReturnType.FullName == "UnityEngine.GameObject" &&
              selection.Parameters.Select(p => p.ParameterType.FullName).SequenceEqual(new[] { "UnityEngine.GameObject", "KeyHints" }) &&
              !Calls(selection).Any(m => m.DeclaringType.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal)),
            "selection filter preserves the selected GameObject contract without invoking native Unity methods");

        MethodDefinition prefix = patch.Methods.Single(m => m.Name == "Prefix");
        Check(prefix.ReturnType.FullName == "System.Void" && !prefix.Parameters.Any(p => p.ParameterType.IsByReference) &&
              Calls(prefix).Any(m => m.Name == "PrepareKeyHintUpdate"),
            "non-skipping prefix prepares this invocation's policy");
        MethodDefinition postfix = patch.Methods.Single(m => m.Name == "Postfix");
        Check(postfix.Parameters.Any(p => p.Name == "__runOriginal" && p.ParameterType.FullName == "System.Boolean") &&
              Calls(postfix).Any(m => m.Name == "UpdateKeyHint" && m.Parameters.Count == 2),
            "postfix receives whether another mod skipped original hints");
        MethodDefinition visible = runtime.Methods.Single(m => m.Name == "ShouldShowCustomCombatHints");
        Check(Calls(visible).Any(m => m.Name == "get_IsAchievementsPanelOpen"),
            "achievement panel visibility is excluded like original UI");
        foreach (string method in new[] { "PrepareKeyHintUpdate", "UpdateKeyHint", "HideVanillaWeaponHints" })
            Check(!runtime.Methods.Single(m => m.Name == method).Body.Instructions.Any(i =>
                    i.Operand is FieldReference field && field.Name == "m_combatHints"),
                method + " does not toggle vanilla combat parent after its decision");

        MethodDefinition transpiler = patch.Methods.Single(m => m.Name == "Transpiler");
        MethodDefinition rewrite = patch.Methods.Single(m => m.Name == "RewriteInstructions");
        var strings = rewrite.Body.Instructions.Where(i => i.OpCode.Code == Code.Ldstr).Select(i => (string)i.Operand).ToArray();
        Check(VisibilityFields.All(strings.Contains), "transpiler identifies each exact KeyHints field");
        Check(strings.Contains("FilterCombatHintVisibility"), "transpiler resolves the checked filter signature");
        Check(strings.Contains("FilterCombatHintSelection") && strings.Contains("DisableAll") && strings.Contains("DisableAllExcept"),
            "transpiler resolves original group methods and the selection filter");
        Check(Calls(rewrite).Any(m => m.Name == "MoveLabelsFrom"),
            "existing call labels move to the inserted owner instruction");
        Check(Calls(rewrite).Any(m => m.Name == "IsVisibilityLoad") &&
              Calls(rewrite).Any(m => m.DeclaringType.FullName == "System.InvalidOperationException" && m.Name == ".ctor"),
            "transpiler validates bool-load shape and rejects unexpected coverage");
        Check(Calls(transpiler).Any(m => m.Name == "RewriteInstructions") && transpiler.Body.ExceptionHandlers.Any(h => h.HandlerType == ExceptionHandlerType.Catch) &&
              transpiler.Body.Instructions.Any(i => i.OpCode == OpCodes.Stsfld && i.Operand is FieldReference f && f.Name == "_contractFailure"),
            "unknown IL is caught locally and latches custom key-hint failure instead of aborting plugin startup");
        Check(!Calls(transpiler).Any(m => m.DeclaringType.FullName == "CaptainValheim.CaptainValheimPlugin" ||
              m.DeclaringType.Namespace.StartsWith("UnityEngine", StringComparison.Ordinal)),
            "transpiler failure does not initialize plugin logging or Unity state");
        foreach (string opcode in new[] { "Ldarg_0", "Ldc_I4_0", "Ldnull", "Call" })
            Check(rewrite.Body.Instructions.Any(i => i.Operand is FieldReference field &&
                      field.DeclaringType.FullName == "System.Reflection.Emit.OpCodes" && field.Name == opcode),
                "insertion has the owner/group/filter opcode: " + opcode);

        return assertions;
    }

    private static IEnumerable<MethodReference> Calls(MethodDefinition method) =>
        method.Body.Instructions.Where(i => i.OpCode.Code is Code.Call or Code.Callvirt or Code.Newobj)
            .Select(i => i.Operand).OfType<MethodReference>();

    private static bool IsSetActive(Instruction instruction) =>
        instruction.OpCode.Code == Code.Callvirt && instruction.Operand is MethodReference method &&
        method.DeclaringType.FullName == "UnityEngine.GameObject" && method.Name == "SetActive" &&
        method.Parameters.Count == 1 && method.Parameters[0].ParameterType.FullName == "System.Boolean";

    private static bool IsBoolLoad(Instruction instruction, MethodDefinition method)
    {
        if (instruction.OpCode.Code is Code.Ldc_I4_0 or Code.Ldc_I4_1) return true;
        int index = instruction.OpCode.Code switch
        {
            Code.Ldloc_0 => 0, Code.Ldloc_1 => 1, Code.Ldloc_2 => 2, Code.Ldloc_3 => 3,
            Code.Ldloc or Code.Ldloc_S when instruction.Operand is VariableDefinition variable => variable.Index,
            _ => -1
        };
        return index >= 0 && index < method.Body.Variables.Count &&
               method.Body.Variables[index].VariableType.FullName == "System.Boolean";
    }
}
