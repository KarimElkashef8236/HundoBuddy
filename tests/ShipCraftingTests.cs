using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using HundoBuddy;
using static HundoBuddyTests.Program;

namespace HundoBuddyTests;

/// <summary>
/// Crafting out of the ship's lockers: that the question is replaced in the five places that craft, build or show a recipe,
/// and nowhere else, and that Nitrox still tells the friend about what is being built. What is used up, and what happens
/// when two do it at once, is in StoreNetTests.
/// </summary>
internal static class ShipCraftingTests
{
    private const BindingFlags Any = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

    private static readonly MethodInfo
        Asks = AccessTools.Method(typeof(Inventory), nameof(Inventory.GetPickupCount)),
        AsksBag = AccessTools.Method(typeof(ItemsContainer), nameof(ItemsContainer.GetCount)),
        Uses = AccessTools.Method(typeof(Inventory), nameof(Inventory.DestroyItem));

    private static readonly MethodInfo
        Fulfilled = AccessTools.Method(typeof(CrafterLogic), "IsCraftRecipeFulfilled"),
        Tooltip = AccessTools.Method(typeof(TooltipFactory), "WriteIngredients"),
        Pinned = AccessTools.Method(typeof(uGUI_RecipeEntry), "UpdateIngredients"),
        Consume = AccessTools.Method(typeof(Inventory), "ConsumeResourcesForRecipe"),
        Construct = AccessTools.Method(typeof(Constructable), "Construct");

    public static void Run()
    {
        WireTests.LoadNitrox();
        Places();
        Callers();
        Sizes();
        WithNitrox();
        Texts();
        Sums();
    }

    private static bool Calls(CodeInstruction one, MethodInfo what) => (one.opcode == OpCodes.Call || one.opcode == OpCodes.Callvirt) && Equals(one.operand, what);

    private static MethodInfo Ours(string name) => AccessTools.Method(typeof(ShipCrafting), name);

    private static void Places()
    {
        void Place(string what, MethodInfo target, MethodInfo asked, string answer, Func<IEnumerable<CodeInstruction>, IEnumerable<CodeInstruction>> rewrite, int more)
        {
            List<CodeInstruction> before = PatchProcessor.GetOriginalInstructions(target), after = rewrite(PatchProcessor.GetOriginalInstructions(target)).ToList();
            int asks = before.Count(i => Calls(i, asked)), left = after.Count(i => Calls(i, asked)), ours = after.Count(i => Calls(i, Ours(answer)));
            // What the old call took from the stack and gave back, the new one has to take and give as well.
            var takes = new[] { asked.DeclaringType }.Concat(asked.GetParameters().Select(p => p.ParameterType)).ToList();
            takes.AddRange(Enumerable.Repeat(target.DeclaringType, more));
            bool fits = Ours(answer).ReturnType == asked.ReturnType && Ours(answer).GetParameters().Select(p => p.ParameterType).SequenceEqual(takes);
            Check($"crafting: {what} asks about the lockers as well", asks == 1 && left == 0 && ours == 1 && fits && after.Count == before.Count + more,
                $"{asks} asked, {left} left, {ours} ours, fits {fits}, {before.Count} -> {after.Count}");
        }
        Place("whether a recipe can be made", Fulfilled, Asks, "Count", ShipCrafting.Asks_Transpiler, 0);
        Place("the tooltip", Tooltip, Asks, "Count", ShipCrafting.Asks_Transpiler, 0);
        Place("a pinned recipe", Pinned, AsksBag, "CountPinned", ShipCrafting.Pinned_Transpiler, 0);
        Place("whoever pays for a recipe", Consume, Uses, "UseToCraft", ShipCrafting.Crafts_Transpiler, 0);
        Place("the builder tool", Construct, Uses, "UseToBuild", ShipCrafting.Builds_Transpiler, 1);

        // Another mod or a newer game may jump right to the call. Then the jump has to pass by what we put before it.
        var jumped = new CodeInstruction(OpCodes.Callvirt, Uses) { labels = { default } };
        List<CodeInstruction> code = ShipCrafting.Builds_Transpiler(new[] { new CodeInstruction(OpCodes.Nop), jumped }).ToList();
        Check("crafting: a jump to the call lands before what we add", code.Count == 3 && code[1].opcode == OpCodes.Ldarg_0 && code[1].labels.Count == 1 && code[2].labels.Count == 0);
    }

    /// <summary>Everything in the game that asks these two, so that an update that adds one is noticed.</summary>
    private static void Callers()
    {
        static Type Outer(Type type) => type.DeclaringType == null ? type : Outer(type.DeclaringType);
        string[] Of(MethodInfo asked)
        {
            byte[] token = BitConverter.GetBytes(asked.MetadataToken);
            var found = new List<string>();
            foreach (Type type in AccessTools.GetTypesFromAssembly(typeof(Inventory).Assembly))
            {
                foreach (MethodBase method in type.GetMethods(Any).Cast<MethodBase>().Concat(type.GetConstructors(Any)))
                {
                    byte[] code = method.GetMethodBody()?.GetILAsByteArray();
                    for (int i = 0; code != null && i + 4 < code.Length; i++)
                    {
                        if (code[i] is 0x28 or 0x6F && code[i + 1] == token[0] && code[i + 2] == token[1] && code[i + 3] == token[2] && code[i + 4] == token[3])
                        {
                            found.Add($"{Outer(type).Name}.{method.Name}");
                        }
                    }
                }
            }
            return found.Distinct().OrderBy(n => n, StringComparer.Ordinal).ToArray();
        }
        string[] asks = Of(Asks), uses = Of(Uses);
        string[] notOurs = asks.Except(new[] { "CrafterLogic.IsCraftRecipeFulfilled", "TooltipFactory.WriteIngredients" }).ToArray();
        Check("crafting: everyone else who asks about the bag still hears of the bag only", asks.Length - notOurs.Length == 2 && notOurs.Length > 0
            && notOurs.All(n => n.StartsWith("Player.") || n.StartsWith("PlayerDamageSounds.") || n.StartsWith("PlayerWorldArrows.")), string.Join(", ", asks));
        Check("crafting: only these two use something up", uses.SequenceEqual(new[] { "Constructable.Construct", "Inventory.ConsumeResourcesForRecipe" }), string.Join(", ", uses));
    }

    private static void Sizes()
    {
        // Mono copies methods of up to 20 bytes into their callers, and any size when it is told to.
        const int Copied = 20;
        int Size(MethodInfo method) => method.GetMethodBody().GetILAsByteArray().Length;
        bool IsSafe(MethodInfo method) => Size(method) > Copied * 2 && (method.GetMethodImplementationFlags() & MethodImplAttributes.AggressiveInlining) == 0;
        MethodInfo[] hooked = { Fulfilled, Tooltip, Pinned, Consume, Construct };
        Check("crafting: what is hooked is far too long to be copied into its callers", hooked.All(IsSafe), string.Join(", ", hooked.Select(m => $"{m.Name} {Size(m)}")));
        Check("crafting: what isn't hooked is short enough for that", Size(Asks) <= Copied && Size(Uses) <= Copied, $"{Asks.Name} {Size(Asks)}, {Uses.Name} {Size(Uses)}");
    }

    /// <summary>Nitrox changes Constructable.Construct as well. Whoever comes first, both changes have to be in it.</summary>
    private static void WithNitrox()
    {
        Type patch = Hooks.FindType("NitroxPatcher", "NitroxPatcher.Patches.Dynamic.Constructable_Construct_Patch");
        MethodInfo theirs = patch?.GetMethod("Transpiler", Any), tells = patch?.GetMethod("ConstructionAmountModified", Any);
        if (theirs == null || tells == null)
        {
            Check("crafting: Nitrox still tells of buildings as we know it", false, "not found");
            return;
        }
        IEnumerable<CodeInstruction> Nitrox(IEnumerable<CodeInstruction> code) => ((IEnumerable<CodeInstruction>)theirs.Invoke(null, new object[] { Construct, code })).ToList();
        MethodInfo ours = Ours("UseToBuild"), paint = AccessTools.Method(typeof(Constructable), "UpdateMaterial");

        string Problem(List<CodeInstruction> code)
        {
            int use = code.FindIndex(i => Calls(i, ours)), tell = code.FindIndex(i => Calls(i, tells)), show = code.FindLastIndex(i => Calls(i, paint));
            if (code.Count(i => Calls(i, ours)) != 1 || code.Count(i => Calls(i, tells)) != 1 || code.Any(i => Calls(i, Uses)))
            {
                return $"used at {use}, told at {tell}";
            }
            if (!(use < show && show == tell - 3) || code[use - 1].opcode != OpCodes.Ldarg_0 || code[tell - 1].opcode != OpCodes.Ldc_I4_1 || code[tell - 2].opcode != OpCodes.Ldarg_0)
            {
                return $"in the wrong order: used at {use}, shown at {show}, told at {tell}";
            }
            var labels = new HashSet<Label>(code.SelectMany(i => i.labels));
            bool lost = code.Any(i => i.operand is Label to && !labels.Contains(to));
            // A refusal leaves before the friend is told, as without us.
            int refuses = code.FindIndex(use, i => i.opcode == OpCodes.Ret);
            return lost ? "a jump leads nowhere" : refuses < 0 || refuses > tell ? "a missing part no longer ends it" : null;
        }
        List<CodeInstruction> oursFirst = Nitrox(ShipCrafting.Builds_Transpiler(PatchProcessor.GetOriginalInstructions(Construct))).ToList();
        List<CodeInstruction> theirsFirst = ShipCrafting.Builds_Transpiler(Nitrox(PatchProcessor.GetOriginalInstructions(Construct))).ToList();
        Check("crafting: Nitrox tells of a building after us", Problem(oursFirst) == null, Problem(oursFirst) ?? "");
        Check("crafting: and before us", Problem(theirsFirst) == null, Problem(theirsFirst) ?? "");
        Check("crafting: and the code is the same both ways", oursFirst.Select(i => $"{i.opcode} {i.operand as MemberInfo}").SequenceEqual(theirsFirst.Select(i => $"{i.opcode} {i.operand as MemberInfo}")));

        // For the bag it is still Nitrox that tells, out of ItemsContainer.DestroyItem. For a locker it is the same message.
        Guid thing = Guid.NewGuid();
        object packet = NitroxBridge.Stores.Resolve() ? NitroxBridge.Stores.UsedUpPacket(thing) : null;
        object id = packet?.GetType().GetProperty("Id")?.GetValue(packet);
        Check("crafting: the message about a used thing is Nitrox's own", packet?.GetType().FullName == "Nitrox.Model.Subnautica.Packets.EntityDestroyed"
            && id?.ToString() == thing.ToString(), $"{packet} {id}");
        Check("crafting: menus and pinned recipes can be told to look again", ShipCrafting.Resolve());
    }

    private static void Texts()
    {
        const string Green = "<color=#94DE00FF>Titanium x4</color>", Red = "<color=#DF4026FF>Titanium x4 (3)</color>";
        Check("crafting: the tooltip says how many come from the lockers", ShipCrafting.Mark(Green, 4, 1, 9) == Green + "\n<size=80%>3 from lockers</size>"
            && ShipCrafting.Mark(Green, 4, 0, 4) == Green + "\n<size=80%>4 from lockers</size>");
        Check("crafting: and nothing when the bag has enough, or both together haven't", ShipCrafting.Mark(Green, 4, 4, 9) == Green && ShipCrafting.Mark(Red, 4, 1, 2) == Red
            && ShipCrafting.Mark(Green, 4, 0, 0) == Green);
    }

    private static void Sums()
    {
        var game = new StoreNetTests.SimWorld();
        StoreNetTests.SimShelf Add(StoreUse use, bool isThere, params TechType[] things)
        {
            var shelf = new StoreNetTests.SimShelf { Room = 9, Use = use, Constructed = isThere };
            shelf.Things.AddRange(things.Select(t => new StoreNetTests.SimThing { Type = t }));
            game.Shelves.Add(shelf);
            return shelf;
        }
        StoreNetTests.SimShelf first = Add(StoreUse.Open, true, TechType.Lead, TechType.Lead, TechType.Titanium);
        Add(StoreUse.CarryAll, true, TechType.Lead);
        Add(StoreUse.Private, true, TechType.Lead);
        Add(StoreUse.Vehicle, true, TechType.Lead);
        Add(StoreUse.Machine, true, TechType.Lead);
        Add(StoreUse.Open, false, TechType.Lead);
        var sum = new Dictionary<TechType, int> { [TechType.Quartz] = 7 };
        ShipCrafting.AddUp(game.Shelves, sum);
        bool isRight = sum.Count == 2 && sum[TechType.Lead] == 3 && sum[TechType.Titanium] == 1;
        first.Remove(first.Things[0]);
        ShipCrafting.AddUp(game.Shelves, sum);
        var worker = new StoreWorker(game);
        int used = 0;
        while (worker.UseUp(TechType.Lead) != null)
        {
            used++;
        }
        Check("crafting: as many are counted as can be used", isRight && sum[TechType.Lead] == 2 && used == 2, $"{sum[TechType.Lead]} counted, {used} used");
    }
}
