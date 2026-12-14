namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::System.Text;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    internal static class EnchantmentText
    {
        internal const uint Navy = 0xFF0B246E, Green = 0xFF28763C, Red = 0xFFB32C35;
        private static readonly Dictionary<ulong, string> cache = new Dictionary<ulong, string>();
        private static readonly Dictionary<ulong, long> cachedHour = new Dictionary<ulong, long>();

        internal static string Name(string recipe) { return JournalText.Get("Arcana.Enchantment." + recipe + ".Name"); }

        internal static string Remaining(EnchantmentRecord record)
        {
            long hour = record.Timed ? (long)Math.Ceiling(SimClock.ConvertFromTicks(Math.Max(0L, record.Expires - SimClock.CurrentTicks), TimeUnit.Hours)) : record.Expires;
            string text;
            long seen;
            long stamp = hour * 64L + Math.Max(0, Math.Min(63, record.Uses));
            if (cache.TryGetValue(record.Id, out text) && cachedHour.TryGetValue(record.Id, out seen) && seen == stamp) return text;
            text = Build(record);
            cache[record.Id] = text;
            cachedHour[record.Id] = stamp;
            return text;
        }

        private static string Build(EnchantmentRecord record)
        {
            if (record.Uses > 0) return JournalText.Format("Arcana.Enchant.Status.Uses", record.Uses);
            if (record.Permanent) return JournalText.Format("Arcana.Enchant.Status.Duration", JournalText.Get("Arcana.Journal.Grimoire.Enchantment.Duration.Legendary"));
            if (record.Lifetime) return JournalText.Format("Arcana.Enchant.Status.Duration", JournalText.Get("Arcana.Journal.Grimoire.Enchantment.Duration.Master"));
            return JournalText.Format("Arcana.Enchant.Status.Remaining", Span(record.Expires - SimClock.CurrentTicks));
        }

        internal static string Span(long ticks)
        {
            int hours = Math.Max(1, (int)Math.Ceiling(SimClock.ConvertFromTicks(Math.Max(0L, ticks), TimeUnit.Hours)));
            int days = hours / 24;
            hours %= 24;
            string dayText = days == 1 ? JournalText.Get("Arcana.Enchant.Time.Day") : JournalText.Format("Arcana.Enchant.Time.Days", days);
            string hourText = hours == 1 ? JournalText.Get("Arcana.Enchant.Time.Hour") : JournalText.Format("Arcana.Enchant.Time.Hours", hours);
            if (days == 0) return hourText;
            if (hours == 0) return dayText;
            return JournalText.Format("Arcana.Enchant.Time.DaysAndHours", dayText, hourText);
        }

        internal static string Describe(GameObject obj)
        {
            StringBuilder text = new StringBuilder();
            foreach (EnchantmentRecord record in EnchantmentRuntime.On(obj))
            {
                if (record.Timed && record.Expires <= SimClock.CurrentTicks) continue;

                if (text.Length > 0) text.Append("\n\n");
                text.Append(JournalText.Format("Arcana.Enchant.Status.Name", Name(record.Recipe)));
                EnchantmentRecipe recipe = EnchantmentCatalog.Find(record.Recipe);
                if (recipe != null)
                {
                    string type = JournalText.Get("Arcana.Journal.Grimoire.Type." + (recipe.Household ? "Household" : "Inventory"));
                    string typeLine = JournalText.Format("Arcana.Enchant.Status.Type", type);
                    bool inactive = recipe.Household ? !EnchantmentRuntime.IsPlaced(obj) : !EnchantmentRuntime.PersonallyCarried(record, obj);
                    text.Append('\n').Append(typeLine);
                    if (inactive) text.Append(' ').Append(JournalText.Get("Arcana.Enchant.Status.InactiveSuffix"));
                }
                text.Append('\n').Append(Remaining(record));
            }
            return text.ToString();
        }

        internal static string Tooltip(GameObject obj)
        {
            if (obj == null || obj.HasBeenDestroyed) return String.Empty;
            string enchantments = Describe(obj);
            if (String.IsNullOrEmpty(enchantments)) return String.Empty;
            return JournalText.Format("Arcana.Enchant.Hover", obj.GetLocalizedName(), enchantments);
        }

        internal static void Forget(ulong id) { cache.Remove(id); cachedHour.Remove(id); }

        internal static void Clear() { cache.Clear(); cachedHour.Clear(); }

        internal static string State(EnchantmentState state)
        {
            switch (state)
            {
                case EnchantmentState.Active: return JournalText.Get("Arcana.Enchant.State.Active");
                case EnchantmentState.Suppressed: return JournalText.Get("Arcana.Enchant.State.Suppressed");
                case EnchantmentState.Away: return JournalText.Get("Arcana.Enchant.State.Away");
                default: return JournalText.Get("Arcana.Enchant.State.Inactive");
            }
        }

        internal static UIImage Icon(Sim actor)
        {
            UIImage image = UIManager.LoadUIImage(new ResourceKey(ResourceUtils.HashString64("SupernaturalExpanded.UI.Grimoire.Category.Enchantments"), 0x2F7D0004, 0));
            return image ?? UIManager.LoadUIImage(OccultActionIcons.For(actor));
        }
    }

    internal sealed class EnchantmentChoice : IAbilityChoice, IAbilityChoiceMetadata, IAbilityChoiceDetails, IAbilityChoiceOrder
    {
        internal readonly EnchantmentRecipe Recipe;
        private readonly Sim actor;
        private readonly PerkRecord perks;
        private readonly string reason;
        private readonly CostQuote quote;
        private readonly bool affordable;
        private readonly bool unlocked, hasIngredients, compatible;
        private readonly GrimoireIngredient[] ingredients;

        internal EnchantmentChoice(Sim actor, GameObject target, EnchantmentRecipe recipe, PerkRecord perks, CastingRules rules, IngredientInventory inventory)
        {
            this.actor = actor;
            this.perks = perks;
            Recipe = recipe;
            reason = EnchantingRules.Failure(actor, target, recipe, perks, rules, inventory, out quote);
            affordable = quote.Affordable(actor, rules);
            ingredients = inventory.For(recipe.IngredientIds);
            SpellKnowledgeSkill learned = SpellKnowledge.Read(actor.SimDescription, false);
            unlocked = learned != null && learned.KnowsEnchantment(recipe.Id) && recipe.Tier <= EnchantmentCatalog.UnlockedTier(perks);
            hasIngredients = quote.Kind == ChargeKind.Free || inventory.Pick(recipe.IngredientIds) != null;
            compatible = EnchantingRules.Compatible(actor, target, recipe);
        }

        internal bool Shown(ChoiceFilter filter)
        {
            if (filter == ChoiceFilter.All) return compatible;
            return compatible && unlocked && (filter == ChoiceFilter.Unlocked || hasIngredients);
        }

        public int Order { get { return Recipe.Tier; } }
        public string Reason { get { return reason == null ? null : JournalText.Get(reason); } }

        public string Name { get { return EnchantmentText.Name(Recipe.Id); } }
        public string ColumnKey { get { return "Arcana.Journal.Grimoire.Column.Tier"; } }
        public string Value { get { return EnchantmentCatalog.TierName(Recipe.Tier); } }
        public uint Color { get { return Recipe.Tier <= EnchantmentCatalog.UnlockedTier(perks) ? EnchantmentText.Green : EnchantmentText.Red; } }
        public string Body { get { return JournalText.Get("Arcana.Enchantment." + Recipe.Id + ".Description"); } }
        public string Benefit { get { return JournalText.Format("Arcana.Journal.Grimoire.Enchantment.Effect", JournalText.Get("Arcana.Enchantment." + Recipe.Id + ".Effect")); } }
        public string Description { get { return Body; } }

        public List<ChoiceRun> Details
        {
            get
            {
                List<ChoiceRun> runs = new List<ChoiceRun>();
                runs.Add(new ChoiceRun(JournalText.Get("Arcana.Enchant.Detail.PowerLabel"), EnchantmentText.Navy, true));
                runs.Add(new ChoiceRun(MagicCostRules.Number(quote.Upfront), affordable ? EnchantmentText.Green : EnchantmentText.Red, false, WordGap));
                runs.Add(new ChoiceRun(JournalText.Get(Recipe.Uses > 0 ? "Arcana.Enchant.Detail.UsesLabel" : "Arcana.Journal.Grimoire.Details.DurationLabel"), EnchantmentText.Navy, false, ItemGap));
                AppendNumbers(runs, Recipe.Uses > 0 ? Recipe.Uses.ToString() : EnchantmentCatalog.DurationText(Recipe, perks), EnchantmentText.Green, WordGap);
                runs.Add(new ChoiceRun(JournalText.Get("Arcana.Enchant.Detail.Ingredients"), EnchantmentText.Navy, true));
                if (quote.Kind == ChargeKind.Free)
                {
                    runs.Add(new ChoiceRun(JournalText.Get("Arcana.Enchant.Detail.NoIngredientsRequired"), EnchantmentText.Green, false, WordGap));
                    return runs;
                }
                List<string> seen = new List<string>();
                for (int i = 0; i < ingredients.Length; i++)
                {
                    if (seen.Contains(ingredients[i].Id)) continue;
                    if (seen.Count > 0) runs.Add(new ChoiceRun(JournalText.Get("Arcana.Enchant.Detail.Separator"), EnchantmentText.Navy, false));
                    seen.Add(ingredients[i].Id);
                    runs.Add(new ChoiceRun(ingredients[i].Name, ingredients[i].Owned ? EnchantmentText.Green : EnchantmentText.Red, false, WordGap));
                }
                return runs;
            }
        }

        private static void AppendNumbers(List<ChoiceRun> runs, string text, uint numberColor, float gap)
        {
            int start = 0;
            while (start < text.Length)
            {
                bool numeric = Char.IsDigit(text[start]);
                int end = start + 1;
                while (end < text.Length && Char.IsDigit(text[end]) == numeric) end++;
                runs.Add(new ChoiceRun(text.Substring(start, end - start), numeric ? numberColor : EnchantmentText.Navy, false, gap));
                gap = 0f;
                start = end;
            }
        }

        private const float ItemGap = 36f, WordGap = 6f;

        public ResourceKey ImageKey { get { return ResourceKey.kInvalidResourceKey; } }
        public UIImage Icon { get { return EnchantmentText.Icon(actor); } }
        public bool HideIfDisabled { get { return false; } }
        public int Price { get { return 0; } }
        public LifetimeRewardCategories LifetimeRewardCategory { get { return LifetimeRewardCategories.All; } }
        public bool IsSameAs(IUIRewardTrait other) { return Object.ReferenceEquals(this, other); }
        public bool IsTraitDisabled() { return reason != null; }
        public bool HasRequiredChip(out string name) { name = String.Empty; return false; }
    }

    internal sealed class EnchantedChoice : IAbilityChoice, IAbilityChoiceMetadata
    {
        internal readonly EnchantmentRecord Record;
        internal readonly ulong Group;
        private readonly Sim actor;
        private readonly string name, body, state;
        private readonly uint color;

        internal EnchantedChoice(Sim actor, EnchantmentRecord record)
        {
            this.actor = actor;
            Record = record;
            Group = record.Group;
            name = EnchantmentText.Name(record.Recipe);
            body = EnchantmentText.Remaining(record);
            EnchantmentState current = EnchantmentRuntime.StateOf(record);
            state = EnchantmentText.State(current);
            color = current == EnchantmentState.Active ? EnchantmentText.Green : EnchantmentText.Navy;
        }

        internal EnchantedChoice(Sim actor, ulong group, string objectName, List<EnchantmentSlot> slots, EnchantmentState current)
        {
            this.actor = actor;
            Group = group;
            name = objectName;
            StringBuilder text = new StringBuilder();
            foreach (EnchantmentSlot slot in slots)
            {
                if (text.Length > 0) text.Append(JournalText.Get("Arcana.Enchant.Detail.Separator"));
                text.Append(EnchantmentText.Name(slot.Recipe));
            }
            body = text.ToString();
            state = EnchantmentText.State(current);
            color = current == EnchantmentState.Active ? EnchantmentText.Green : EnchantmentText.Navy;
        }

        public string Name { get { return name; } }
        public string ColumnKey { get { return "Arcana.Enchant.Column.State"; } }
        public string Value { get { return state; } }
        public uint Color { get { return color; } }
        public string Body { get { return body; } }
        public string Benefit { get { return body; } }
        public string Description { get { return body; } }
        public ResourceKey ImageKey { get { return ResourceKey.kInvalidResourceKey; } }
        public UIImage Icon { get { return EnchantmentText.Icon(actor); } }
        public bool HideIfDisabled { get { return false; } }
        public int Price { get { return 0; } }
        public LifetimeRewardCategories LifetimeRewardCategory { get { return LifetimeRewardCategories.All; } }
        public bool IsSameAs(IUIRewardTrait other) { return Object.ReferenceEquals(this, other); }
        public bool IsTraitDisabled() { return false; }
        public bool HasRequiredChip(out string name) { name = String.Empty; return false; }
    }

    internal sealed class InfusionChoice : IAbilityChoice
    {
        internal readonly int Emotion;
        private readonly Sim actor;
        private readonly string moodlet;

        internal InfusionChoice(Sim actor, int emotion)
        {
            this.actor = actor;
            Emotion = emotion;
            moodlet = emotion < 0 ? "EnchantedGloom" : "EnchantedDelight";
        }

        public string Name { get { return JournalText.Get("Arcana.Fairy.Moodlet." + moodlet + ".Name"); } }
        public string Body { get { return JournalText.Get(Emotion < 0 ? "Arcana.Enchant.Emotion.Gloom.Description" : "Arcana.Enchant.Emotion.Delight.Description"); } }
        public string Benefit { get { return Body; } }
        public string Description { get { return Body; } }
        public ResourceKey ImageKey { get { return ResourceKey.kInvalidResourceKey; } }
        public UIImage Icon { get { return EnchantmentText.Icon(actor); } }
        public bool HideIfDisabled { get { return false; } }
        public int Price { get { return 0; } }
        public LifetimeRewardCategories LifetimeRewardCategory { get { return LifetimeRewardCategories.All; } }
        public bool IsSameAs(IUIRewardTrait other) { return Object.ReferenceEquals(this, other); }
        public bool IsTraitDisabled() { return false; }
        public bool HasRequiredChip(out string name) { name = String.Empty; return false; }
    }

    internal static class EnchantmentMenu
    {
        internal static EnchantmentRecipe Choose(Sim actor, GameObject target)
        {
            List<EnchantmentChoice> choices = Choices(actor, target);
            ChoiceSource source = delegate(ChoiceFilter filter)
            {
                List<IAbilityChoice> rows = new List<IAbilityChoice>();
                foreach (EnchantmentChoice choice in choices) if (choice.Shown(filter)) rows.Add(choice);
                return rows;
            };
            EnchantmentChoice picked = AbilityChoiceDialog.Show(source, ChoiceFilter.Ready, "Arcana.Enchant.Title",
                "Arcana.Enchant.Column", "Arcana.Enchant.Accept", null, null) as EnchantmentChoice;
            return picked == null ? null : picked.Recipe;
        }

        private static List<EnchantmentChoice> Choices(Sim actor, GameObject target)
        {
            List<EnchantmentChoice> rows = new List<EnchantmentChoice>();
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription);
            CastingRules rules = MagicCasters.ReadRules(actor, perks);
            IngredientInventory inventory = IngredientInventory.Read(actor, target);
            foreach (EnchantmentRecipe recipe in EnchantmentCatalog.Recipes)
                if (EnchantingRules.Compatible(actor, target, recipe))
                    rows.Add(new EnchantmentChoice(actor, target, recipe, perks, rules, inventory));
            return rows;
        }

        internal static EnchantmentRecord ChooseReplaced(Sim actor, List<EnchantmentRecord> own, EnchantmentRecipe incoming)
        {
            if (own.Count == 1)
                return Confirm(JournalText.Format("Arcana.Enchant.Replace.Confirm", EnchantmentText.Name(own[0].Recipe), EnchantmentText.Name(incoming.Id))) ? own[0] : null;
            return ChooseRecord(actor, own, "Arcana.Enchant.Replace.Title", "Arcana.Enchant.Replace.Accept", "Arcana.Enchant.Replace.Prompt");
        }

        internal static EnchantmentRecord ChooseRecord(Sim actor, List<EnchantmentRecord> records, string titleKey, string acceptKey, string promptKey)
        {
            List<IAbilityChoice> rows = new List<IAbilityChoice>();
            foreach (EnchantmentRecord record in records) rows.Add(new EnchantedChoice(actor, record));
            EnchantedChoice picked = AbilityChoiceDialog.Show(rows, titleKey, "Arcana.Enchant.Column", acceptKey, promptKey) as EnchantedChoice;
            return picked == null ? null : picked.Record;
        }

        internal static bool Holds(Sim actor, ulong group)
        {
            if (group == 0UL) return false;
            long now = SimClock.CurrentTicks;
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(actor.SimDescription))
                if (slot.KnownRecipe && slot.Group == group && (slot.Expires <= 0L || slot.Expires > now)) return true;
            return false;
        }

        // At capacity, choose one object to release only after the replacement enchantment succeeds.
        internal static bool MakeRoom(Sim actor, PerkRecord perks, out ulong release)
        {
            release = 0UL;
            int limit = FairyEnchantments.Capacity(perks);
            ulong id = actor.SimDescription.SimDescriptionId;
            if (limit < 0 || FairyEnchantments.ActiveCount(id) < limit) return true;
            Dictionary<ulong, List<EnchantmentSlot>> groups = new Dictionary<ulong, List<EnchantmentSlot>>();
            long now = SimClock.CurrentTicks;
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(actor.SimDescription))
            {
                if (!slot.KnownRecipe || (slot.Expires > 0L && slot.Expires <= now)) continue;
                List<EnchantmentSlot> list;
                if (!groups.TryGetValue(slot.Group, out list)) groups[slot.Group] = list = new List<EnchantmentSlot>();
                list.Add(slot);
            }
            List<IAbilityChoice> rows = new List<IAbilityChoice>();
            foreach (KeyValuePair<ulong, List<EnchantmentSlot>> group in groups)
            {
                EnchantmentRecord record = FairyEnchantments.Find(group.Value[0].Id);
                GameObject obj = EnchantmentRuntime.Resolve(record);
                string name = obj != null ? obj.CatalogName : record != null ? ShapeName(record.Shape) : JournalText.Get("Arcana.Enchant.Release.Elsewhere");
                EnchantmentState state = record == null ? EnchantmentState.Away : EnchantmentRuntime.StateOf(record);
                rows.Add(new EnchantedChoice(actor, group.Key, name, group.Value, state));
            }
            if (rows.Count == 0) return false;
            if (!EnableDialogs()) return false;
            EnchantedChoice picked = AbilityChoiceDialog.Show(rows, "Arcana.Enchant.Release.Title", "Arcana.Enchant.Release.Column",
                "Arcana.Enchant.Release.Accept", "Arcana.Enchant.Release.Prompt") as EnchantedChoice;
            if (picked == null) return false;
            release = picked.Group;
            return FairyEnchantments.ActiveCount(id) - 1 < limit;
        }

        private static string ShapeName(string shape)
        {
            int slash = shape == null ? -1 : shape.IndexOf('/');
            string name = slash < 0 ? null : shape.Substring(slash + 1);
            return string.IsNullOrEmpty(name) ? JournalText.Get("Arcana.Enchant.Release.Elsewhere") : name;
        }

        internal static bool ChooseEmotion(Sim actor, out int emotion)
        {
            emotion = 1;
            List<IAbilityChoice> rows = new List<IAbilityChoice>();
            rows.Add(new InfusionChoice(actor, 1));
            rows.Add(new InfusionChoice(actor, -1));
            InfusionChoice picked = AbilityChoiceDialog.Show(rows, "Arcana.Enchant.Emotion.Title", "Arcana.Enchant.Emotion.Column",
                "Arcana.Enchant.Emotion.Accept", "Arcana.Enchant.Emotion.Prompt") as InfusionChoice;
            if (picked == null) return false;
            emotion = picked.Emotion;
            return true;
        }

        internal static bool Confirm(string prompt)
        {
            return EnableDialogs() && TwoButtonDialog.Show(prompt, JournalText.Get("Arcana.Common.Yes"), JournalText.Get("Arcana.Common.No"));
        }

        private static bool EnableDialogs() { return ModalDialog.EnableModalDialogs; }
    }

    // Extend an object's native tooltip first; use a fallback only when it has none.
    internal static class EnchantmentHoverTips
    {
        private static WindowBase observed;
        private static GameObject hovered;
        private static ulong hoveredId;
        private static int nextCheck, entered, lastText, nextContext, nextInventoryFallback;
        private static WindowBase fallbackCell;
        private static ulong fallbackId;
        private static bool fallbackHadNativePanel;
        private static Vector2 fallbackMouse;
        private static SimpleTextTooltip tooltip;
        private static string shownText, shownDetails, itemName, fallbackText;

        internal static void Start()
        {
            Stop();
            nextCheck = nextContext = nextInventoryFallback = System.Environment.TickCount;
            EnchantmentTooltipMerge.Start();
            observed = UIManager.GetMainWindow();
            if (observed != null) observed.Tick += OnTick;
        }

        internal static void Stop()
        {
            if (observed != null && !observed.Disposed) observed.Tick -= OnTick;
            observed = null;
            try { Reset(); }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Releasing enchantment hover", error); }
            finally
            {
                try { EnchantmentTooltipMerge.Stop(); }
                catch (ResetException) { throw; }
                catch (Exception error) { JournalBootstrap.ReportOnce("Releasing enchantment tooltip merge", error); }
                finally { nextCheck = 0; fallbackCell = null; fallbackId = 0UL; fallbackHadNativePanel = false; }
            }
        }

        private static void Reset() { Reset(false); }

        private static void Reset(bool preserveNativeFade)
        {
            SimpleTextTooltip old = tooltip;
            tooltip = null;
            shownText = shownDetails = itemName = fallbackText = null;
            hovered = null;
            hoveredId = 0UL;
            try
            {
                if (preserveNativeFade && old == null) EnchantmentTooltipMerge.ReleaseHover();
                else EnchantmentTooltipMerge.Restore();
            }
            finally { if (old != null) old.Dispose(); }
        }

        private static void OnTick(WindowBase sender, UIEventArgs args)
        {
            int now = System.Environment.TickCount;

            if (unchecked(now - nextCheck) < 0) return;
            nextCheck = unchecked(now + (hoveredId == 0UL ? 100 : 33));
            try
            {
                EnchantmentTooltipMerge.Sweep();
                if (FairyEnchantments.Records.Count == 0) { Reset(); return; }

                if (global::Sims3.Gameplay.Gameflow.CurrentGameSpeed == global::Sims3.SimIFace.Gameflow.GameSpeed.Pause
                    && unchecked(now - nextContext) >= 0)
                {
                    nextContext = unchecked(now + 1000);
                    EnchantmentRuntime.WatchContext();
                }
                if (UIManager.GetModalWindow() != null
                    || Sims3.UI.Hud.PieMenu.IsVisible) { Reset(); return; }
                Vector2 mouse = UIManager.GetCursorPosition();
                WindowBase hit = UIManager.GetWindowFromPoint(mouse);
                ulong id;

                bool nativeInventoryCell = TryInventoryGridGuid(hit, mouse, out id);
                if (!nativeInventoryCell) id = HoveredId(hit);
                bool inventoryHover = nativeInventoryCell || IsInventoryHover(hit);
                if (!nativeInventoryCell && id == 0UL && inventoryHover)
                {
                    InventoryItemWin cell = PickInventoryCell(hit, mouse);
                    if (cell != null) id = InventoryGuid(cell);
                }
                if (!nativeInventoryCell && id == 0UL && inventoryHover)
                {
                    bool nativeVisible = EnchantmentTooltipMerge.NativePanelVisible(tooltip == null ? null : tooltip.TooltipWindow, mouse);
                    if (fallbackCell != hit || Math.Abs(mouse.x - fallbackMouse.x) > 3f || Math.Abs(mouse.y - fallbackMouse.y) > 3f || unchecked(now - nextInventoryFallback) >= 0 || (nativeVisible && !fallbackHadNativePanel))
                    {
                        fallbackCell = hit; fallbackMouse = mouse;
                        nextInventoryFallback = unchecked(now + 500);
                        fallbackId = InventoryByNativeTitle(mouse);
                    }
                    fallbackHadNativePanel = nativeVisible;
                    id = fallbackId;
                }
                else { fallbackCell = null; fallbackId = 0UL; fallbackHadNativePanel = false; }
                if (id == 0UL || !EnchantmentRuntime.IsEnchanted(id))
                {
                    Reset(!(inventoryHover && id != 0UL));
                    return;
                }
                if (hoveredId != id)
                {
                    Reset(!inventoryHover);
                    hovered = GlobalFunctions.ConvertGuidToObject<GameObject>(new ObjectGuid(id));
                    if (hovered == null || hovered.HasBeenDestroyed || !EnchantmentRuntime.IsEnchanted(hovered)) { Reset(); return; }
                    hoveredId = id;
                    entered = now;
                    lastText = unchecked(now - 500);
                }
                if (hovered == null || hovered.HasBeenDestroyed || !EnchantmentRuntime.IsEnchanted(hovered)) { Reset(); return; }

                if (hovered is Sims3.Gameplay.Objects.Arcana.GrandioseGrimoire && !hovered.InInventory) return;
                int elapsed = unchecked(now - entered);
                if (shownText == null || unchecked(now - lastText) >= 500)
                {
                    shownDetails = EnchantmentText.Describe(hovered);
                    if (String.IsNullOrEmpty(shownDetails)) { Reset(); return; }
                    itemName = hovered.GetLocalizedName();
                    shownText = JournalText.Format("Arcana.Enchant.Hover", itemName, shownDetails);
                    lastText = now;
                    EnchantmentTooltipMerge.Warm(shownDetails);
                }
                EnchantmentTooltipMerge.Prepare();
                if (EnchantmentTooltipMerge.TryAttach(itemName, shownDetails, tooltip == null ? null : tooltip.TooltipWindow, mouse)
                    || (!String.IsNullOrEmpty(hovered.CatalogName) && hovered.CatalogName != itemName
                        && EnchantmentTooltipMerge.TryAttach(hovered.CatalogName, shownDetails, tooltip == null ? null : tooltip.TooltipWindow, mouse)))
                {
                    if (tooltip != null) { tooltip.Dispose(); tooltip = null; }
                    return;
                }
                if (EnchantmentTooltipMerge.NativePanelVisible(tooltip == null ? null : tooltip.TooltipWindow, mouse))
                {
                    if (tooltip != null) { EnchantmentTooltipMerge.Restore(); tooltip.Dispose(); tooltip = null; }
                    return;
                }

                if (hovered is Sims3.Gameplay.Objects.Spawners.Relic) return;

                if (elapsed > TooltipManager.TOOLTIP_DEFAULT_TIMEOUT_TIME * 1000f)
                {
                    if (tooltip != null) tooltip.TooltipWindow.Visible = false;
                    return;
                }
                if (elapsed < TooltipManager.TOOLTIP_DEFAULT_START_TIME * 1000f + 300f) return;
                if (tooltip == null || fallbackText != shownText)
                {
                    if (tooltip != null) { EnchantmentTooltipMerge.Restore(); tooltip.Dispose(); }
                    tooltip = new SimpleTextTooltip(itemName);
                    fallbackText = shownText;
                    IgnoreMouse(tooltip.TooltipWindow);
                }
                EnchantmentTooltipMerge.AttachFallback(tooltip.TooltipWindow as Text, shownDetails);
                Position(mouse);
            }
            catch (ResetException) { Reset(); throw; }
            catch (Exception error)
            {
                Reset();
                JournalBootstrap.ReportOnce("Showing enchanted object hover text", error);
            }
        }

        private static ulong HoveredId(WindowBase window)
        {
            SceneMgrWindow scene = UIManager.GetSceneWindow();
            for (int depth = 0; window != null && depth < 16; depth++, window = window.Parent)
            {
                InventoryItemWin inventory = window as InventoryItemWin;
                if (inventory != null)
                {
                    return InventoryGuid(inventory);
                }
                if (window == scene)
                {
                    if (!scene.ForwardingEventsToGame || scene.MapViewModeEnabled || scene.IgnoreMouseFromCamera) return 0UL;
                    ScenePickArgs pick = scene.GetPreviousMouseMovePickArgs();
                    return pick.mObjectType == ScenePickObjectType.Object ? pick.mObjectId : 0UL;
                }
            }
            return 0UL;
        }

        private static bool IsInventoryHover(WindowBase window)
        {
            for (int depth = 0; window != null && depth < 16; depth++, window = window.Parent)
            {
                if (window is InventoryItemWin || window.GetType().Name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) >= 0) return true;
                if (window == UIManager.GetSceneWindow()) return false;
            }
            return false;
        }

        private static bool TryInventoryGridGuid(WindowBase hit, Vector2 mouse, out ulong id)
        {
            id = 0UL;
            for (int depth = 0; hit != null && depth < 16; depth++, hit = hit.Parent)
            {
                if (hit == UIManager.GetSceneWindow()) break;
                ItemGrid grid = hit as ItemGrid;
                if (grid == null || grid.Disposed || !grid.Visible) continue;
                ItemGridCellItem cell = new ItemGridCellItem();
                if (!grid.GetItemAtPosition(grid.ScreenToWindow(mouse), ref cell)) continue;
                InventoryItemWin item = cell.mWin as InventoryItemWin;
                if (item == null || item.Disposed) continue;

                IInventoryItemStack stack = cell.mTag as IInventoryItemStack;
                if (stack != null) id = stack.Count > 0 ? stack.TopObject.Value : 0UL;
                else if (cell.mTag is ObjectGuid) id = ((ObjectGuid)cell.mTag).Value;
                else id = InventoryGuid(item);
                return true;
            }
            return false;
        }

        private static InventoryItemWin PickInventoryCell(WindowBase window, Vector2 mouse)
        {
            for (int depth = 0; window != null && depth < 12; depth++, window = window.Parent)
            {
                if (window == UIManager.GetSceneWindow()) break;
                if (window is InventoryItemWin) return (InventoryItemWin)window;
                if (window.GetType().Name.IndexOf("Inventory", StringComparison.OrdinalIgnoreCase) < 0) continue;
                int budget = 128;
                InventoryItemWin cell = PickInventoryChild(window, mouse, 0, ref budget);
                if (cell != null) return cell;
            }
            return null;
        }

        private static InventoryItemWin PickInventoryChild(WindowBase window, Vector2 mouse, int depth, ref int budget)
        {
            if (window == null || window.Disposed || !window.Visible || depth > 6 || --budget < 0) return null;
            Vector2 origin = window.WindowToScreen(new Vector2(0f, 0f));
            Rect area = window.Area;
            if (mouse.x < origin.x || mouse.y < origin.y || mouse.x > origin.x + area.Width || mouse.y > origin.y + area.Height) return null;
            InventoryItemWin cell = window as InventoryItemWin;
            if (cell != null) return cell;
            for (uint i = 0; i < 128 && budget > 0; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                cell = PickInventoryChild(child, mouse, depth + 1, ref budget);
                if (cell != null) return cell;
            }
            return null;
        }

        private static ulong InventoryByNativeTitle(Vector2 mouse)
        {
            Sim actor = Sim.ActiveActor;
            if (actor == null || actor.Inventory == null || !EnchantmentTooltipMerge.NativePanelVisible(tooltip == null ? null : tooltip.TooltipWindow, mouse)) return 0UL;
            ulong found = 0UL;
            foreach (GameObject item in actor.Inventory.FindAll<GameObject>(false))
            {
                if (item == null || item.HasBeenDestroyed) continue;
                string name = item.GetLocalizedName();
                if (!EnchantmentTooltipMerge.HasVisibleName(name, tooltip == null ? null : tooltip.TooltipWindow, mouse)
                    && !EnchantmentTooltipMerge.HasVisibleName(item.CatalogName, tooltip == null ? null : tooltip.TooltipWindow, mouse)) continue;
                if (found != 0UL && found != item.ObjectId.Value) return 0UL;
                found = item.ObjectId.Value;
            }
            return found;
        }

        private static ulong InventoryGuid(InventoryItemWin window)
        {
            if (window.Tag is IInventoryItemStack || window.Tag is ObjectGuid || window.Tag is IGameObject) return ItemGuid(window.Tag, 0);
            ulong id = ItemGuid(window.Tag, 0);
            if (id != 0UL) return id;

            id = ReadItemMembers(window, 0);
            return id != 0UL ? id : ReadTypedItemMembers(window);
        }

        private static ulong ItemGuid(object value, int depth)
        {
            if (value == null || depth > 2) return 0UL;
            IInventoryItemStack stack = value as IInventoryItemStack;
            if (stack != null) return stack.Count > 0 ? stack.TopObject.Value : 0UL;
            if (value is ObjectGuid) return ((ObjectGuid)value).Value;
            IGameObject item = value as IGameObject;
            if (item != null) return item.ObjectId.Value;
            return ReadItemMembers(value, depth + 1);
        }

        private static readonly string[] ItemMembers = { "ItemStack", "InventoryItemStack", "Stack", "TopObject", "Item", "InventoryItem", "ObjectId", "ObjectGuid", "Object", "mItemStack", "mInventoryItemStack", "mStack", "mItem", "mInventoryItem", "mObjectId", "mObjectGuid", "mInventoryStack", "mInventoryItemStackData", "StackData", "mStackData", "TopObjectId", "mTopObject", "mObject", "ItemObject", "mItemObject" };
        private static ulong ReadItemMembers(object value, int depth)
        {
            if (value == null || depth > 2) return 0UL;
            Type type = value.GetType();
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
            foreach (string name in ItemMembers)
            {
                try
                {
                    PropertyInfo property = type.GetProperty(name, flags);
                    object member = property != null && property.GetIndexParameters().Length == 0 ? property.GetValue(value, null) : null;
                    if (member == null)
                    {
                        FieldInfo field = type.GetField(name, flags);
                        if (field != null) member = field.GetValue(value);
                    }
                    if (member == null || Object.ReferenceEquals(member, value)) continue;
                    if (member is ulong && (name.IndexOf("ObjectId", StringComparison.OrdinalIgnoreCase) >= 0 || name.IndexOf("ObjectGuid", StringComparison.OrdinalIgnoreCase) >= 0)) return (ulong)member;
                    ulong id = ItemGuid(member, depth + 1);
                    if (id != 0UL) return id;
                }
                catch (ResetException) { throw; }
                catch (TargetInvocationException error) { if (error.InnerException is ResetException) throw error.InnerException; }
                catch (Exception) { }
            }
            return 0UL;
        }

        private static ulong ReadTypedItemMembers(InventoryItemWin window)
        {
            const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.DeclaredOnly;
            for (Type type = window.GetType(); type != null && type != typeof(WindowBase); type = type.BaseType)
            {
                foreach (FieldInfo field in type.GetFields(flags))
                {
                    if (!typeof(IInventoryItemStack).IsAssignableFrom(field.FieldType) && !typeof(IGameObject).IsAssignableFrom(field.FieldType)
                        && field.FieldType != typeof(ObjectGuid)) continue;
                    try { ulong id = ItemGuid(field.GetValue(window), 0); if (id != 0UL) return id; }
                    catch (ResetException) { throw; }
                    catch (Exception) { }
                }
            }
            return 0UL;
        }

        private static void Position(Vector2 mouse)
        {
            WindowBase window = tooltip.TooltipWindow;
            WindowBase parent = window.Parent;
            WindowBase main = UIManager.GetMainWindow();
            Vector2 position = parent.ScreenToWindow(mouse + new Vector2(18f, 22f));
            Vector2 lower = parent.ScreenToWindow(main.WindowToScreen(new Vector2(0f, 0f)));
            Vector2 upper = parent.ScreenToWindow(main.WindowToScreen(new Vector2(main.Area.Width, main.Area.Height)));
            Rect area = window.Area;
            position.x = Math.Max(lower.x, Math.Min(position.x, upper.x - area.Width));
            position.y = Math.Max(lower.y, Math.Min(position.y, upper.y - area.Height));
            window.Area = new Rect(position.x, position.y, position.x + area.Width, position.y + area.Height);
            window.Visible = true;
            window.MoveToFront();
        }

        private static void IgnoreMouse(WindowBase window)
        {
            if (window == null) return;
            window.IgnoreMouse = true;
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                IgnoreMouse(child);
            }
        }
    }

    internal static class EnchantmentTooltipMerge
    {
        private static WindowBase layer, attached;
        private static uint simpleId;
        private static Text simpleText, footer;
        private static Layout footerLayout;
        private static readonly List<Layout> extraLayouts = new List<Layout>();
        private static readonly List<Text> extraFooters = new List<Text>();
        private static string original, baseText, merged, details;
        private static Rect originalArea;
        private static float expectedHeight, expectedWidth;
        private static Color originalInk, maskedInk;
        private static bool titleMasked, retiring;
        private static readonly Dictionary<WindowBase, Rect> backgrounds = new Dictionary<WindowBase, Rect>();

        internal static void Start()
        {
            Stop();
            SimpleTextTooltip probe = new SimpleTextTooltip(String.Empty);
            try
            {
                layer = probe.TooltipWindow.Parent;
                simpleId = probe.TooltipWindow.ID;
            }
            finally { probe.Dispose(); }
        }

        internal static void Stop() { try { Restore(); } finally { layer = null; } }

        internal static void ReleaseHover()
        {
            retiring = true;
            Sweep();
        }

        internal static void Sweep()
        {
            if (!retiring) return;
            if (attached == null || attached.Disposed || !attached.Visible
                || (simpleText != null && simpleText.Caption != merged)) Restore();
        }

        internal static void Restore()
        {
            if (attached != null && !attached.Disposed)
            {
                Rect current = attached.Area;
                bool ownsCaption = simpleText == null || simpleText.Caption == merged;
                if (simpleText != null && ownsCaption) simpleText.Caption = original;
                RestoreInk();

                if (ownsCaption && Math.Abs(current.Height - expectedHeight) < 1f && Math.Abs(current.Width - expectedWidth) < 1f)
                    attached.Area = new Rect(current.TopLeft.x, current.TopLeft.y,
                        current.TopLeft.x + originalArea.Width, current.TopLeft.y + originalArea.Height);
                if (simpleText == null)
                    foreach (KeyValuePair<WindowBase, Rect> part in backgrounds)
                    {
                        if (part.Key.Disposed || part.Key.Parent != attached) continue;
                        Rect first = part.Value, actual = part.Key.Area;
                        if (Math.Abs(actual.Width - (first.Width + expectedWidth - originalArea.Width)) < 1f
                            && Math.Abs(actual.Height - (first.Height + expectedHeight - originalArea.Height)) < 1f) part.Key.Area = first;
                    }
            }
            ClearExtraFooters();
            if (footerLayout != null) footerLayout.Dispose();
            footerLayout = null;
            backgrounds.Clear(); expectedHeight = expectedWidth = 0f;
            titleMasked = retiring = false;
            attached = null;
            simpleText = footer = null;
            original = baseText = merged = details = null;
        }

        internal static bool TryAttach(string name, string enchantments, WindowBase fallback, Vector2 mouse)
        {
            if (String.IsNullOrEmpty(name) || String.IsNullOrEmpty(enchantments) || layer == null || layer.Disposed) return false;
            Sweep();
            if (attached != null && attached != fallback)
            {
                if (attached.Disposed || !attached.Visible || (simpleText != null && simpleText.Caption != merged)) Restore();
                else if (!HasName(attached, name, 0, true))
                {
                    ReleaseHover();
                }
                else if (simpleText == null && (footer == null || footer.Disposed || footer.Parent != attached)) Restore();
                else
                {
                    retiring = false;
                    if (details != enchantments || Math.Abs(attached.Area.Height - expectedHeight) > 1f
                        || Math.Abs(attached.Area.Width - expectedWidth) > 1f) Paint(enchantments);
                    return true;
                }
            }
            for (uint i = 0; i < 512; i++)
            {
                WindowBase candidate = layer.GetChildByIndex(i);
                if (candidate == null) break;
                if (candidate == fallback || !candidate.Visible || candidate.Disposed) continue;

                Text rootText = candidate as Text;
                bool simple = rootText != null && (candidate.ID == simpleId || MatchesName(rootText.Caption, name) || MatchesRichTitle(rootText.Caption, name));
                Rect area = candidate.Area;

                if (area.Width > 600f || area.Height > 600f || area.Width < 20f || area.Height < 15f) continue;
                if (!HasName(candidate, name, 0, true)) continue;
                Vector2 top = candidate.WindowToScreen(new Vector2(0f, 0f));
                if (Math.Abs(top.x - mouse.x) > 650f || Math.Abs(top.y - mouse.y) > 650f) continue;
                if (attached != null) Restore();
                attached = candidate;
                retiring = false;
                originalArea = candidate.Area;
                if (!simple) RememberBackgrounds(candidate, originalArea);
                simpleText = simple ? candidate as Text : null;
                original = simpleText == null ? null : simpleText.Caption;
                if (simpleText != null) originalInk = simpleText.TextColor;
                baseText = original;
                if (original != null && original.EndsWith("\n" + enchantments, StringComparison.Ordinal))
                    baseText = original.Substring(0, original.Length - enchantments.Length - 1);
                Paint(enchantments);
                return true;
            }
            return false;
        }

        private static bool HasName(WindowBase window, string name, int depth, bool rich)
        {
            if (depth > 5 || window == footer || extraFooters.Contains(window as Text)) return false;
            Text text = window as Text;
            if (text != null && (MatchesName(text.Caption, name) || (rich && MatchesRichTitle(text.Caption, name)))) return true;
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = window.GetChildByIndex(i);
                if (child == null) break;
                if (child.Visible && HasName(child, name, depth + 1, rich)) return true;
            }
            return false;
        }

        internal static bool MatchesName(string caption, string name)
        {
            if (String.IsNullOrEmpty(caption) || String.IsNullOrEmpty(name)) return false;
            caption = Normalize(caption);
            name = Normalize(name);
            if (!caption.StartsWith(name, StringComparison.CurrentCultureIgnoreCase)) return false;
            return caption.Length == name.Length || Char.IsWhiteSpace(caption[name.Length])
                || caption[name.Length] == '(' || caption[name.Length] == '[' || caption[name.Length] == ':';
        }

        private static bool MatchesRichTitle(string caption, string name)
        {
            if (String.IsNullOrEmpty(caption) || String.IsNullOrEmpty(name)) return false;
            caption = Normalize(caption); name = Normalize(name);
            int offset = caption.Length - name.Length;
            return offset > 0 && Char.IsWhiteSpace(caption[offset - 1])
                && caption.EndsWith(name, StringComparison.CurrentCultureIgnoreCase);
        }

        private static string Normalize(string value)
        {
            return String.Join(" ", value.Split((char[])null, StringSplitOptions.RemoveEmptyEntries));
        }

        private static bool VisiblePanel(WindowBase candidate, WindowBase fallback, out Rect area, out Vector2 top)
        {
            area = new Rect(0f, 0f, 0f, 0f);
            top = new Vector2(0f, 0f);
            if (candidate == fallback || candidate.Disposed || !candidate.Visible) return false;
            area = candidate.Area;
            if (area.Width < 20f || area.Height < 15f || area.Width > 600f || area.Height > 600f) return false;
            top = candidate.WindowToScreen(new Vector2(0f, 0f));
            return true;
        }

        internal static bool HasVisibleName(string name, WindowBase fallback, Vector2 mouse)
        {
            if (String.IsNullOrEmpty(name) || layer == null || layer.Disposed) return false;
            for (uint i = 0; i < 512; i++)
            {
                WindowBase candidate = layer.GetChildByIndex(i);
                if (candidate == null) break;
                Rect area;
                Vector2 top;
                if (!VisiblePanel(candidate, fallback, out area, out top)) continue;
                if (Math.Abs(top.x - mouse.x) > 350f || Math.Abs(top.y - mouse.y) > 350f) continue;
                if (HasName(candidate, name, 0, !(candidate is Text && candidate.ID == simpleId))) return true;
            }
            return false;
        }

        private static void RememberBackgrounds(WindowBase panel, Rect bounds)
        {
            for (uint i = 0; i < 64; i++)
            {
                WindowBase child = panel.GetChildByIndex(i);
                if (child == null) break;
                if (child is Text || !child.Visible) continue;
                Rect area = child.Area;

                if (Math.Abs(area.TopLeft.x) < 4f && Math.Abs(area.TopLeft.y) < 4f
                    && Math.Abs(area.Width - bounds.Width) < 8f && Math.Abs(area.Height - bounds.Height) < 8f)
                    backgrounds[child] = area;
            }
        }

        internal static bool NativePanelVisible(WindowBase fallback, Vector2 mouse)
        {
            if (layer == null || layer.Disposed) return false;
            for (uint i = 0; i < 512; i++)
            {
                WindowBase candidate = layer.GetChildByIndex(i);
                if (candidate == null) break;
                Rect area;
                Vector2 top;
                if (!VisiblePanel(candidate, fallback, out area, out top)) continue;
                if (mouse.x >= top.x - 100f && mouse.x <= top.x + area.Width + 100f
                    && mouse.y >= top.y - 100f && mouse.y <= top.y + area.Height + 100f) return true;
            }
            return false;
        }

        internal static string Append(string nativeText, string enchantments)
        {
            return JournalText.Format("Arcana.Enchant.Hover.Append", nativeText, enchantments);
        }

        internal static void Prepare()
        {
            if (footer != null && !footer.Disposed) return;
            if (footerLayout != null) footerLayout.Dispose();
            footerLayout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.EnchantmentTooltipFooter), UICategory.Tooltips);
            footer = NativeLayouts.Root<Text>(footerLayout, NativeLayouts.EnchantmentTooltipFooter);
            footer.DisposeOnDetach = false;
            footer.IgnoreMouse = true;
            footer.Visible = false;
            if (footer.Parent != null) footer.Parent.RemoveChild(footer);
        }

        internal static void Warm(string enchantments)
        {
            if (String.IsNullOrEmpty(enchantments)) return;
            Prepare();
            int runs = 1; // reserve the title run used by native Text roots
            bool normal = false;
            foreach (string line in enchantments.Split('\n'))
            {
                if (IsWarning(line)) { runs += 2; normal = false; }
                else if (!normal) { runs++; normal = true; }
            }
            FooterAt(Math.Min(runs, 24) - 1);
        }

        private static bool IsWarning(string line)
        {
            string suffix = " " + JournalText.Get("Arcana.Enchant.Status.InactiveSuffix");
            return line == JournalText.Format("Arcana.Enchant.Status.Type", JournalText.Get("Arcana.Journal.Grimoire.Type.Inventory")) + suffix
                || line == JournalText.Format("Arcana.Enchant.Status.Type", JournalText.Get("Arcana.Journal.Grimoire.Type.Household")) + suffix;
        }

        private static Text AttachLabel(int index, string caption, uint color)
        {
            Text label = FooterAt(index);
            if (label.Parent != attached)
            {
                if (label.Parent != null) label.Parent.RemoveChild(label);
                attached.AddChild(label);
            }
            label.Caption = caption;
            label.TextColor = new Color(color);
            label.Visible = true;
            return label;
        }

        private static float Measure(Text label, float width)
        {
            label.Area = new Rect(0f, 0f, width, 20f);
            label.AutoSize(false);
            return label.Area.Width;
        }

        private static void ClearExtraFooters()
        {
            foreach (Layout layout in extraLayouts) layout.Dispose();
            extraLayouts.Clear();
            extraFooters.Clear();
        }

        private static Text FooterAt(int index)
        {
            if (index == 0) return footer;
            while (extraFooters.Count < index)
            {
                Layout layout = UIManager.LoadLayoutAndAddToWindow(NativeLayouts.Key(NativeLayouts.EnchantmentTooltipFooter), UICategory.Tooltips);
                Text label = NativeLayouts.Root<Text>(layout, NativeLayouts.EnchantmentTooltipFooter);
                extraLayouts.Add(layout);
                extraFooters.Add(label);
                label.DisposeOnDetach = false;
                label.IgnoreMouse = true;
                label.Visible = false;
                if (label.Parent != null) label.Parent.RemoveChild(label);
            }
            return extraFooters[index - 1];
        }

        internal static void AttachFallback(Text window, string enchantments)
        {
            if (window == null || window.Disposed) return;
            if (attached == window && details == enchantments && window.Caption == merged) return;
            Restore();
            attached = simpleText = window;
            originalArea = window.Area;
            original = baseText = window.Caption;
            originalInk = window.TextColor;
            Paint(enchantments);
        }

        private static void RestoreInk()
        {
            if (titleMasked && simpleText != null && !simpleText.Disposed && simpleText.TextColor.ARGB == maskedInk.ARGB)
                simpleText.TextColor = originalInk;
            titleMasked = false;
        }

        private static float Height(Text label, float left, float top, float width)
        {
            label.Area = new Rect(left, top, left + width, top + 20f);
            label.AutoSize(true);
            float height = Math.Max(18f, label.Area.Height);
            label.Area = new Rect(left, top, left + width, top + height);
            return height;
        }

        private static float TextWidth(Text label)
        {
            float width = 0f;
            string caption = label.Caption;
            foreach (string line in caption.Split('\n'))
            {
                label.Caption = line;
                width = Math.Max(width, Measure(label, 1000f));
            }
            label.Caption = caption;
            return (float)Math.Ceiling(width) + 4f; // rounding and glyph overhang
        }

        private static void Paint(string enchantments)
        {
            details = enchantments;
            bool warning = false;
            foreach (string line in enchantments.Split('\n')) if (IsWarning(line)) warning = true;
            Rect current = attached.Area;

            bool multiple = enchantments.IndexOf("\n\n", StringComparison.Ordinal) >= 0;
            if (simpleText != null && !warning && !multiple)
            {
                RestoreInk();
                ClearExtraFooters();
                if (footer != null) footer.Visible = false;
                merged = Append(baseText, enchantments);
                simpleText.Caption = merged;
                simpleText.Area = new Rect(current.TopLeft.x, current.TopLeft.y,
                    current.TopLeft.x + Math.Max(240f, originalArea.Width), current.TopLeft.y + originalArea.Height);
                simpleText.AutoSize(true);
                expectedHeight = simpleText.Area.Height;
                expectedWidth = simpleText.Area.Width;
            }
            else
            {
                Prepare();
                const float padding = 10f, gap = 4f;
                float panelWidth = originalArea.Width;
                int used = 0;
                Text title = null;
                if (simpleText != null)
                {
                    // Hide only the native caption's ink and draw it above the footer, preserving its
                    // identity for reuse checks.
                    merged = baseText;
                    simpleText.Caption = merged;
                    if (!titleMasked) originalInk = simpleText.TextColor;
                    maskedInk = new Color(originalInk.ARGB & 0x00FFFFFFu);
                    simpleText.TextColor = maskedInk;
                    titleMasked = true;
                    title = AttachLabel(used++, baseText, originalInk.ARGB);
                    panelWidth = Math.Max(panelWidth, TextWidth(title) + padding * 2f);
                }
                List<Text> normals = new List<Text>();
                List<Text> reds = new List<Text>();
                List<float> widths = new List<float>();
                List<float> redWidths = new List<float>();
                string[] lines = enchantments.Split('\n');
                for (int i = 0; i < lines.Length; i++)
                {
                    string line = lines[i];
                    Text red = null;
                    float redWidth = 0f;
                    if (IsWarning(line))
                    {
                        string suffix = JournalText.Get("Arcana.Enchant.Status.InactiveSuffix");
                        string prefix = line.Substring(0, line.Length - suffix.Length).TrimEnd();
                        Text normal = AttachLabel(used++, prefix, EnchantmentText.Navy);
                        red = AttachLabel(used++, suffix, EnchantmentText.Red);
                        normals.Add(normal);
                        widths.Add(TextWidth(normal));
                        redWidth = TextWidth(red);
                    }
                    else
                    {
                        while (i + 1 < lines.Length && !IsWarning(lines[i + 1])) line += "\n" + lines[++i];
                        Text normal = AttachLabel(used++, line, EnchantmentText.Navy);
                        normals.Add(normal);
                        widths.Add(TextWidth(normal));
                    }
                    reds.Add(red); redWidths.Add(redWidth);
                    float needed = widths[widths.Count - 1] + (red == null ? 0f : gap + redWidth) + padding * 2f;
                    panelWidth = Math.Max(panelWidth, needed);
                }
                // Measure the final width before placing text so translated suffixes wrap without
                // clipping.
                panelWidth = Math.Max(originalArea.Width, Math.Min(panelWidth, 300f));
                float available = panelWidth - padding * 2f;

                attached.Area = new Rect(current.TopLeft.x, current.TopLeft.y, current.TopLeft.x + panelWidth,
                    current.TopLeft.y + Math.Max(current.Height, originalArea.Height));
                float top = originalArea.Height + 4f;
                if (title != null) top = padding + Height(title, padding, padding, available) + gap;
                for (int i = 0; i < normals.Count; i++)
                {
                    Text normal = normals[i], red = reds[i];
                    bool sameLine = red != null && widths[i] + gap + redWidths[i] <= available;
                    float normalHeight = Height(normal, padding, top, sameLine ? widths[i] : available);
                    if (red == null) { top += normalHeight; continue; }
                    float redX = sameLine ? padding + widths[i] + gap : padding;
                    float redY = sameLine ? top : top + normalHeight;
                    float redHeight = Height(red, redX, redY, sameLine ? redWidths[i] : available);
                    top = Math.Max(top + normalHeight, redY + redHeight);
                }
                for (int i = Math.Max(0, used - 1); i < extraFooters.Count; i++) extraFooters[i].Visible = false;
                expectedHeight = top + padding;
                expectedWidth = panelWidth;
                attached.Area = new Rect(current.TopLeft.x, current.TopLeft.y, current.TopLeft.x + panelWidth, current.TopLeft.y + expectedHeight);
                foreach (KeyValuePair<WindowBase, Rect> part in backgrounds)
                {
                    if (part.Key.Disposed || part.Key.Parent != attached) continue;
                    Rect first = part.Value;
                    part.Key.Area = new Rect(first.TopLeft.x, first.TopLeft.y, first.BottomRight.x + panelWidth - originalArea.Width, first.BottomRight.y + expectedHeight - originalArea.Height);
                }
            }
            KeepOnScreen(attached);
        }

        private static void KeepOnScreen(WindowBase window)
        {
            WindowBase parent = window.Parent;
            WindowBase main = UIManager.GetMainWindow();
            Vector2 low = parent.ScreenToWindow(main.WindowToScreen(new Vector2(0f, 0f)));
            Vector2 high = parent.ScreenToWindow(main.WindowToScreen(new Vector2(main.Area.Width, main.Area.Height)));
            Rect area = window.Area;
            float x = Math.Max(low.x, Math.Min(area.TopLeft.x, high.x - area.Width));
            float y = Math.Max(low.y, Math.Min(area.TopLeft.y, high.y - area.Height));
            window.Area = new Rect(x, y, x + area.Width, y + area.Height);
        }
    }
}
