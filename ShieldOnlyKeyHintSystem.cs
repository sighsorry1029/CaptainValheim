using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CaptainValheim;

internal static class ShieldOnlyKeyHintSystem
{
    private static readonly List<KeyHintCell> HintCells = [];
    private static readonly List<ShieldHintRow> ReusableRows = [];
    private static ShieldHintState _lastHintState = ShieldHintState.Hidden;
    private static bool _hasLastHintState;
    private static bool _showingHints;
    private static KeyHints? _preparedOwner;
    private static ShieldHintState _preparedState = ShieldHintState.Hidden;
    private static bool _preparedVisible;

    internal static void InitializeKeyHints(KeyHints hints)
    {
        DestroyHints();
        _hasLastHintState = false;
        _lastHintState = ShieldHintState.Hidden;
        _showingHints = false;
        _preparedOwner = hints;
        _preparedVisible = false;
    }

    internal static void DestroyKeyHints(KeyHints hints)
    {
        if (ReferenceEquals(_preparedOwner, hints))
        {
            Dispose();
        }
    }

    internal static void PrepareKeyHintUpdate(KeyHints hints)
    {
        _preparedOwner = hints;
        _preparedState = ShieldHintState.Hidden;
        Player? player = Player.m_localPlayer;
        _preparedVisible = ShouldShowCustomCombatHints(hints, player) &&
                           TryBuildHintState(player!, out _preparedState) && _preparedState.HasRows;
    }

    // Filter the original visibility decision before SetActive, so vanilla and the
    // postfix never disable/re-enable the same combat hierarchy in a single frame.
    internal static bool FilterCombatHintVisibility(bool vanillaVisible, KeyHints hints, bool combatGroup)
    {
        if (!ReferenceEquals(_preparedOwner, hints) || !_preparedVisible)
        {
            return vanillaVisible;
        }

        return combatGroup || (_preparedState.PreserveWeaponHints && vanillaVisible);
    }

    // Valheim selects the active group before disabling the others. Keep that
    // single selection so shield-only hints never reactivate a disabled hierarchy.
    internal static GameObject? FilterCombatHintSelection(GameObject? selected, KeyHints hints)
    {
        if (!ReferenceEquals(_preparedOwner, hints) || !_preparedVisible)
        {
            return selected;
        }

        if (ReferenceEquals(selected, null))
        {
            return hints.m_combatHints;
        }

        if (!ReferenceEquals(selected, hints.m_combatHints))
        {
            // A native non-combat group wins if the prepared state is stale or
            // another mod selected a different UI context during this update.
            _preparedVisible = false;
        }

        return selected;
    }

    internal static void SuppressCombatHints(KeyHints hints)
    {
        if (ReferenceEquals(_preparedOwner, hints))
        {
            _preparedVisible = false;
        }
    }

    internal static void UpdateKeyHint(KeyHints hints, bool originalRan)
    {
        if (hints == null)
        {
            return;
        }

        // A prefix from another mod may own the entire hints update for its custom
        // equipment. Respect that replacement instead of toggling its UI afterward.
        if (!originalRan || !ReferenceEquals(_preparedOwner, hints) || !_preparedVisible)
        {
            HideHints();
            RememberHintState(ShieldHintState.Hidden);
            return;
        }

        ShieldHintState state = _preparedState;
        if (_showingHints && _hasLastHintState && _lastHintState.Equals(state))
        {
            HideVanillaWeaponHints(hints, state.PreserveWeaponHints);
            return;
        }

        BuildHintRows(state, ReusableRows);
        EnsureHints(hints, ReusableRows.Count);
        if (HintCells.Count == 0)
        {
            return;
        }

        HideVanillaWeaponHints(hints, state.PreserveWeaponHints);
        for (int index = 0; index < HintCells.Count; index++)
        {
            KeyHintCell cell = HintCells[index];
            if (index >= ReusableRows.Count)
            {
                cell.SetActive(false);
                continue;
            }

            ShieldHintRow row = ReusableRows[index];
            cell.Set(row.Label, row.Keys, hideExtraTexts: row.Keys.Count <= 1);
        }

        HintCells[0].RebuildParentLayout();
        RememberHintState(state);
        _showingHints = true;
    }

    private static bool TryBuildHintState(Player player, out ShieldHintState state)
    {
        state = ShieldHintState.Hidden;
        ItemDrop.ItemData? leftItem = player.LeftItem;
        ItemDrop.ItemData? rightItem = player.RightItem;
        if (leftItem?.m_shared?.m_itemType != ItemDrop.ItemData.ItemType.Shield ||
            !ShieldRuntimeSystem.TryGetDefinition(leftItem, out SecondaryAttackDefinition definition) ||
            definition.ShieldSpecial is not { } shieldBehavior)
        {
            return false;
        }

        bool shieldOnly = rightItem == null;
        bool pathOwnsPrimary = PathOfValheimanBridge.OwnsPrimary(player);
        bool pathOwnsSecondary = PathOfValheimanBridge.OwnsSecondary(player);
        bool hasCharge = shieldBehavior.HasShieldCharge && shieldBehavior.ShieldChargeDistance > 0f &&
                         !pathOwnsSecondary && !PathOfValheimanBridge.BlocksCaptainCharge(player) &&
                         ShieldRuntimeSystem.IsShieldFeatureAllowed(
                             player, leftItem, CaptainValheimPlugin.Settings.WeaponCompatibility.AllowCharge.Value);
        state = new ShieldHintState(
            Localization.instance?.GetSelectedLanguage() ?? "",
            ZInput.IsGamepadActive(),
            preserveWeaponHints: !shieldOnly || pathOwnsPrimary || pathOwnsSecondary,
            hasCharge,
            shieldOnly && shieldBehavior.HasShieldPrimaryAttack && !pathOwnsPrimary,
            shieldOnly && shieldBehavior.HasShieldThrow && !pathOwnsSecondary,
            ResolveButtonLabel("Attack"),
            ResolveButtonLabel("Block"),
            ResolveButtonLabel("SecondaryAttack"));
        return state.HasRows;
    }

    private static void BuildHintRows(ShieldHintState state, List<ShieldHintRow> rows)
    {
        rows.Clear();
        if (state.HasCharge)
        {
            rows.Add(new ShieldHintRow(
                CaptainValheimLocalization.Text("captainvalheim_hint_charge"),
                [state.BlockKey, state.SecondaryAttackKey]));
        }

        if (state.HasPrimaryAttack)
        {
            rows.Add(new ShieldHintRow(
                CaptainValheimLocalization.Text("captainvalheim_hint_attack"),
                [state.AttackKey]));
        }

        if (state.HasThrow)
        {
            rows.Add(new ShieldHintRow(
                CaptainValheimLocalization.Text("captainvalheim_hint_throw"),
                [state.SecondaryAttackKey]));
        }
    }

    private static bool ShouldShowCustomCombatHints(KeyHints hints, Player? player)
    {
        return player != null &&
               !player.IsDead() &&
               GameAccess.KeyHintsEnabled(hints) &&
               !player.InPlaceMode() &&
               !Hud.IsPieceSelectionVisible() &&
               !Hud.InRadial() &&
               !InventoryGui.IsVisible() &&
               !Menu.IsVisible() &&
               !Console.IsVisible() &&
               !Game.IsPaused() &&
               (Chat.instance == null || !Chat.instance.IsChatDialogWindowVisible()) &&
               (InventoryGui.instance == null ||
                 (!InventoryGui.instance.IsSkillsPanelOpen &&
                  !InventoryGui.instance.IsTrophisPanelOpen &&
                  !InventoryGui.instance.IsAchievementsPanelOpen &&
                  !InventoryGui.instance.IsTextPanelOpen)) &&
               !PlayerCustomizaton.IsBarberGuiVisible() &&
               player.GetDoodadController() == null;
    }

    private static void HideVanillaWeaponHints(KeyHints hints, bool preserveWeaponHints)
    {
        // The untargeted unarmed branch does not set these children. Clear any
        // previous weapon's flags on entry as well as preserving mixed weapon hints.
        if (preserveWeaponHints)
        {
            return;
        }

        SetVanillaCombatHintActive(hints.m_bowDrawGP, false);
        SetVanillaCombatHintActive(hints.m_bowDrawKB, false);
        SetVanillaCombatHintActive(hints.m_primaryAttackGP, false);
        SetVanillaCombatHintActive(hints.m_primaryAttackKB, false);
        SetVanillaCombatHintActive(hints.m_secondaryAttackGP, false);
        SetVanillaCombatHintActive(hints.m_secondaryAttackKB, false);
    }

    private static void SetVanillaCombatHintActive(GameObject? hint, bool active)
    {
        if (hint != null)
        {
            hint.SetActive(active);
        }
    }

    private static void EnsureHints(KeyHints hints, int count)
    {
        GameObject? template = ResolveCombatHintTemplate(hints);
        if (template == null || template.transform.parent == null)
        {
            return;
        }

        if (HintCells.Count > 0 && HintCells[0].Root.transform.parent != template.transform.parent)
        {
            DestroyHints();
        }

        while (HintCells.Count < count)
        {
            KeyHintCell? cell = KeyHintCell.CloneFrom(
                template,
                $"CaptainValheim_ShieldOnlyHint_{HintCells.Count}");
            if (cell == null)
            {
                break;
            }

            cell.MoveBefore(template);
            HintCells.Add(cell);
        }

        foreach (KeyHintCell cell in HintCells)
        {
            cell.MoveBefore(template);
        }
    }

    private static GameObject? ResolveCombatHintTemplate(KeyHints hints)
    {
        GameObject? preferredPrimary = ZInput.IsGamepadActive() ? hints.m_primaryAttackGP : hints.m_primaryAttackKB;
        if (KeyHintCell.IsUsableTemplate(preferredPrimary))
        {
            return preferredPrimary;
        }

        GameObject? alternatePrimary = ZInput.IsGamepadActive() ? hints.m_primaryAttackKB : hints.m_primaryAttackGP;
        if (KeyHintCell.IsUsableTemplate(alternatePrimary))
        {
            return alternatePrimary;
        }

        GameObject? preferredSecondary = ZInput.IsGamepadActive() ? hints.m_secondaryAttackGP : hints.m_secondaryAttackKB;
        if (KeyHintCell.IsUsableTemplate(preferredSecondary))
        {
            return preferredSecondary;
        }

        GameObject? alternateSecondary = ZInput.IsGamepadActive() ? hints.m_secondaryAttackKB : hints.m_secondaryAttackGP;
        if (KeyHintCell.IsUsableTemplate(alternateSecondary))
        {
            return alternateSecondary;
        }

        if (hints.m_combatHints == null)
        {
            return null;
        }

        Transform? parent = KeyHintCell.FindParentWithTemplates(hints.m_combatHints, ZInput.IsGamepadActive() ? "Gamepad" : "Keyboard")
                            ?? KeyHintCell.FindParentWithTemplates(hints.m_combatHints, "Keyboard")
                            ?? KeyHintCell.FindParentWithTemplates(hints.m_combatHints, "Gamepad")
                            ?? hints.m_combatHints.transform;
        foreach (Transform child in parent)
        {
            if (KeyHintCell.IsUsableTemplate(child.gameObject))
            {
                return child.gameObject;
            }
        }

        return null;
    }

    private static string ResolveButtonLabel(string button)
    {
        bool gamepad = ZInput.IsGamepadActive();
        string buttonName = button;
        if (gamepad && button.Equals("Attack", System.StringComparison.OrdinalIgnoreCase))
        {
            buttonName = "JoyAttack";
        }
        else if (gamepad && button.Equals("Block", System.StringComparison.OrdinalIgnoreCase))
        {
            buttonName = "JoyBlock";
        }
        else if (gamepad && button.Equals("SecondaryAttack", System.StringComparison.OrdinalIgnoreCase))
        {
            buttonName = "JoySecondaryAttack";
        }

        string boundKey = ZInput.instance?.GetBoundKeyString(buttonName, emptyStringOnMissing: true) ?? "";
        if (!string.IsNullOrWhiteSpace(boundKey))
        {
            return Localization.instance != null ? Localization.instance.Localize(boundKey) : boundKey;
        }

        return button switch
        {
            "Attack" => gamepad ? "RT" : "LMB",
            "Block" => gamepad ? "LB" : "RMB",
            _ => gamepad ? "RB" : "MMB"
        };
    }

    private static void HideHints()
    {
        if (!_showingHints)
        {
            return;
        }

        foreach (KeyHintCell cell in HintCells)
        {
            cell.SetActive(false);
        }

        if (HintCells.Count > 0)
        {
            HintCells[0].RebuildParentLayout();
        }

        _showingHints = false;
    }

    internal static void Dispose()
    {
        DestroyHints();
        ReusableRows.Clear();
        _lastHintState = ShieldHintState.Hidden;
        _hasLastHintState = false;
        _showingHints = false;
        _preparedOwner = null;
        _preparedVisible = false;
        _preparedState = ShieldHintState.Hidden;
    }

    private static void DestroyHints()
    {
        foreach (KeyHintCell cell in HintCells)
        {
            if (cell.Root != null)
            {
                cell.Root.SetActive(false);
                cell.Root.transform.SetParent(null, false);
                Object.Destroy(cell.Root);
            }
        }

        HintCells.Clear();
    }

    private static void RememberHintState(ShieldHintState state)
    {
        _lastHintState = state;
        _hasLastHintState = true;
    }

    private readonly struct ShieldHintState(
        string language,
        bool gamepad,
        bool preserveWeaponHints,
        bool hasCharge,
        bool hasPrimaryAttack,
        bool hasThrow,
        string attackKey,
        string blockKey,
        string secondaryAttackKey)
    {
        internal static readonly ShieldHintState Hidden =
            new("", false, false, false, false, false, "", "", "");

        private readonly string _language = language;
        private readonly bool _gamepad = gamepad;
        internal readonly bool PreserveWeaponHints = preserveWeaponHints;
        internal readonly bool HasCharge = hasCharge;
        internal readonly bool HasPrimaryAttack = hasPrimaryAttack;
        internal readonly bool HasThrow = hasThrow;
        internal readonly string AttackKey = attackKey;
        internal readonly string BlockKey = blockKey;
        internal readonly string SecondaryAttackKey = secondaryAttackKey;

        internal bool HasRows => HasCharge || HasPrimaryAttack || HasThrow;

        internal bool Equals(ShieldHintState other)
        {
            return _gamepad == other._gamepad &&
                   PreserveWeaponHints == other.PreserveWeaponHints &&
                   HasCharge == other.HasCharge &&
                   HasPrimaryAttack == other.HasPrimaryAttack &&
                   HasThrow == other.HasThrow &&
                   string.Equals(AttackKey, other.AttackKey, System.StringComparison.Ordinal) &&
                   string.Equals(BlockKey, other.BlockKey, System.StringComparison.Ordinal) &&
                   string.Equals(SecondaryAttackKey, other.SecondaryAttackKey, System.StringComparison.Ordinal) &&
                   string.Equals(_language, other._language, System.StringComparison.Ordinal);
        }
    }

    private readonly struct ShieldHintRow(string label, IReadOnlyList<string> keys)
    {
        internal readonly string Label = label;
        internal readonly IReadOnlyList<string> Keys = keys;
    }
}

[HarmonyPatch(typeof(KeyHints), "Awake")]
internal static class KeyHintsAwakeShieldOnlyPatch
{
    private static void Postfix(KeyHints __instance)
    {
        ShieldOnlyKeyHintSystem.InitializeKeyHints(__instance);
    }
}

[HarmonyPatch(typeof(KeyHints), "UpdateHints")]
internal static class KeyHintsUpdateShieldOnlyPatch
{
    private static string? _contractFailure;
    private static bool _reportedContractFailure;

    [HarmonyPriority(Priority.First)]
    private static void Prefix(KeyHints __instance)
    {
        if (_contractFailure != null)
        {
            if (!_reportedContractFailure)
            {
                // Transpilers can run again when another mod changes the patch
                // chain. Clean up existing cells at the next main-thread update.
                ShieldOnlyKeyHintSystem.Dispose();
                CaptainValheimPlugin.ModLogger.LogWarning(
                    $"Shield key hints disabled because the game's hint update is unsupported: {_contractFailure}");
                _reportedContractFailure = true;
            }

            return;
        }

        ShieldOnlyKeyHintSystem.PrepareKeyHintUpdate(__instance);
    }

    private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
    {
        List<CodeInstruction> source = new(instructions);
        try
        {
            List<CodeInstruction> result = RewriteInstructions(source);
            _contractFailure = null;
            _reportedContractFailure = false;
            return result;
        }
        catch (InvalidOperationException exception)
        {
            // Validation happens before mutating any input instruction. Keep the
            // entire native update and disable only our optional hint display.
            _contractFailure = exception.Message;
            return source;
        }
    }

    private static List<CodeInstruction> RewriteInstructions(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo setActive = typeof(GameObject).GetMethod(nameof(GameObject.SetActive), [typeof(bool)])!;
        MethodInfo filter = typeof(ShieldOnlyKeyHintSystem).GetMethod(nameof(ShieldOnlyKeyHintSystem.FilterCombatHintVisibility), BindingFlags.Static | BindingFlags.NonPublic)!;
        MethodInfo selectionFilter = typeof(ShieldOnlyKeyHintSystem).GetMethod(nameof(ShieldOnlyKeyHintSystem.FilterCombatHintSelection), BindingFlags.Static | BindingFlags.NonPublic)!;
        MethodInfo suppress = typeof(ShieldOnlyKeyHintSystem).GetMethod(nameof(ShieldOnlyKeyHintSystem.SuppressCombatHints), BindingFlags.Static | BindingFlags.NonPublic)!;
        MethodInfo disableAll = typeof(KeyHints).GetMethod("DisableAll", BindingFlags.Instance | BindingFlags.NonPublic, null, Type.EmptyTypes, null)
                                ?? throw new InvalidOperationException("KeyHints.DisableAll() is missing.");
        MethodInfo disableAllExcept = typeof(KeyHints).GetMethod("DisableAllExcept", BindingFlags.Instance | BindingFlags.NonPublic, null, [typeof(GameObject)], null)
                                      ?? throw new InvalidOperationException("KeyHints.DisableAllExcept(GameObject) is missing.");
        if (disableAll.ReturnType != typeof(void) || disableAllExcept.ReturnType != typeof(void))
        {
            throw new InvalidOperationException("KeyHints group selection has an unexpected return type.");
        }

        Dictionary<string, int> counts = new()
        {
            [nameof(KeyHints.m_bowDrawGP)] = 0,
            [nameof(KeyHints.m_bowDrawKB)] = 0,
            [nameof(KeyHints.m_primaryAttackGP)] = 0,
            [nameof(KeyHints.m_primaryAttackKB)] = 0,
            [nameof(KeyHints.m_secondaryAttackGP)] = 0,
            [nameof(KeyHints.m_secondaryAttackKB)] = 0
        };
        List<CodeInstruction> source = new(instructions);
        Dictionary<int, int> sites = new(); // 0: child, 1: group, 2: idle, 3: native hide/return
        int groupSelections = 0;
        int emptySelections = 0;
        int hiddenSelections = 0;
        HashSet<string> selectedGroups = new();
        for (int index = 0; index < source.Count; index++)
        {
            CodeInstruction instruction = source[index];
            if (instruction.Calls(disableAllExcept))
            {
                string group = ValidateGroupSelection(source, index);
                if (!selectedGroups.Add(group))
                {
                    throw new InvalidOperationException($"Duplicate KeyHints group selection: {group}.");
                }
                groupSelections++;
                sites.Add(index, 1);
            }
            else if (instruction.Calls(disableAll))
            {
                if (index == 0 || source[index - 1].opcode != OpCodes.Ldarg_0)
                {
                    throw new InvalidOperationException("KeyHints.DisableAll() has an unexpected receiver.");
                }

                emptySelections++;
                bool hidden = index + 1 < source.Count && source[index + 1].opcode == OpCodes.Ret;
                if (hidden) hiddenSelections++;
                sites.Add(index, hidden ? 3 : 2);
            }
            else if (instruction.Calls(setActive) && index >= 3 &&
                source[index - 3].opcode == OpCodes.Ldarg_0 &&
                source[index - 2].opcode == OpCodes.Ldfld &&
                source[index - 2].operand is FieldInfo field && field.DeclaringType == typeof(KeyHints) &&
                IsVisibilityLoad(source[index - 1]))
            {
                if (field.Name == nameof(KeyHints.m_combatHints))
                {
                    throw new InvalidOperationException("KeyHints.UpdateHints contains an unexpected direct combat-group visibility write.");
                }

                if (counts.ContainsKey(field.Name))
                {
                    counts[field.Name]++;
                    sites.Add(index, 0);
                }
            }

            if (sites.ContainsKey(index) && instruction.blocks.Count != 0)
            {
                throw new InvalidOperationException("A KeyHints visibility call has an unexpected exception boundary.");
            }
        }

        if (groupSelections != 7 || emptySelections != 2 || hiddenSelections != 1)
        {
            throw new InvalidOperationException($"Expected 7 group selections and 2 empty selections, found {groupSelections} and {emptySelections}.");
        }

        foreach (KeyValuePair<string, int> count in counts)
        {
            if (count.Value != 1)
            {
                throw new InvalidOperationException($"Expected 1 visibility write for KeyHints.{count.Key}, found {count.Value}.");
            }
        }

        List<CodeInstruction> result = new(source.Count + 37);
        for (int index = 0; index < source.Count; index++)
        {
            CodeInstruction instruction = source[index];
            if (sites.TryGetValue(index, out int kind))
            {
                CodeInstruction first = new(kind == 2 ? OpCodes.Ldnull : OpCodes.Ldarg_0);
                first.MoveLabelsFrom(instruction);
                result.Add(first);
                if (kind == 3)
                {
                    // Preserve the native hide/return gate even if another prefix
                    // changed the player/UI state after our preparation prefix.
                    result.Add(new CodeInstruction(OpCodes.Call, suppress));
                }
                else if (kind == 0)
                {
                    result.Add(new CodeInstruction(OpCodes.Ldc_I4_0));
                    result.Add(new CodeInstruction(OpCodes.Call, filter));
                }
                else
                {
                    if (kind == 2)
                    {
                        result.Add(new CodeInstruction(OpCodes.Ldarg_0));
                    }

                    result.Add(new CodeInstruction(OpCodes.Call, selectionFilter));
                    if (kind == 2)
                    {
                        instruction = new CodeInstruction(instruction.opcode, disableAllExcept);
                    }
                }
            }

            result.Add(instruction);
        }

        return result;
    }

    private static string ValidateGroupSelection(List<CodeInstruction> source, int index)
    {
        bool FieldAt(int offset, string name) => index + offset >= 0 &&
            source[index + offset].opcode == OpCodes.Ldfld &&
            source[index + offset].operand is FieldInfo field &&
            field.DeclaringType == typeof(KeyHints) && field.FieldType == typeof(GameObject) && field.Name == name;
        if (index >= 3 && source[index - 3].opcode == OpCodes.Ldarg_0 && source[index - 2].opcode == OpCodes.Ldarg_0)
        {
            foreach (string name in new[] { "m_radialHints", "m_buildUIHints", "m_buildHints", "m_barberHints", "m_fishingHints", "m_combatHints" })
                if (FieldAt(-1, name)) return name;
        }

        // Inventory is the sole ternary selection. Validate both receivers and
        // branch destinations so an unrelated object on the stack is not filtered.
        bool BranchTo(int from, int to, OpCode shortCode, OpCode longCode) =>
            (source[index + from].opcode == shortCode || source[index + from].opcode == longCode) &&
            source[index + from].operand is Label label && source[index + to].labels.Contains(label);
        if (index >= 8 && source[index - 8].opcode == OpCodes.Ldarg_0 && IsVisibilityLoad(source[index - 7]) &&
            BranchTo(-6, -2, OpCodes.Brtrue_S, OpCodes.Brtrue) &&
            source[index - 5].opcode == OpCodes.Ldarg_0 && FieldAt(-4, "m_inventoryHints") &&
            BranchTo(-3, 0, OpCodes.Br_S, OpCodes.Br) &&
            source[index - 2].opcode == OpCodes.Ldarg_0 && FieldAt(-1, "m_inventoryWithContainerHints"))
        {
            return "inventory";
        }

        throw new InvalidOperationException("KeyHints.DisableAllExcept has an unsupported receiver or group-selection expression.");
    }

    private static bool IsVisibilityLoad(CodeInstruction instruction)
    {
        OpCode code = instruction.opcode;
        return code == OpCodes.Ldc_I4_0 || code == OpCodes.Ldc_I4_1 || code == OpCodes.Ldloc ||
               code == OpCodes.Ldloc_S || code == OpCodes.Ldloc_0 || code == OpCodes.Ldloc_1 ||
               code == OpCodes.Ldloc_2 || code == OpCodes.Ldloc_3;
    }

    private static void Postfix(KeyHints __instance, bool __runOriginal)
    {
        if (_contractFailure == null)
        {
            ShieldOnlyKeyHintSystem.UpdateKeyHint(__instance, __runOriginal);
        }
    }
}

[HarmonyPatch(typeof(KeyHints), "OnDestroy")]
internal static class KeyHintsDestroyShieldOnlyPatch
{
    private static void Postfix(KeyHints __instance)
    {
        ShieldOnlyKeyHintSystem.DestroyKeyHints(__instance);
    }
}
