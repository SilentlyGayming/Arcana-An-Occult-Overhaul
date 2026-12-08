using System;
using System.Collections.Generic;
using System.Text;
using Sims3.Gameplay.Abstracts;
using Sims3.Gameplay.Actors;
using Sims3.Gameplay.CAS;
using Sims3.Gameplay.Utilities;
using Sims3.SimIFace;
using Sims3.UI;
using Sims3.UI.Hud;

namespace SupernaturalExpanded.Journal
{
    // Player-facing text for an enchantment's remaining life, cached until the displayed hour changes.
    internal static class EnchantmentText
    {
        internal const uint Navy = 0xFF0B246E, Green = 0xFF28763C, Red = 0xFFB32C35;
        private static readonly Dictionary<ulong, string> cache = new Dictionary<ulong, string>();
        private static readonly Dictionary<ulong, long> cachedHour = new Dictionary<ulong, long>();

        internal static string Name(string recipe) { return JournalText.Get("Arcana.Enchantment." + recipe + ".Name"); }

        internal static string Remaining(EnchantmentRecord record)
        {
            long hour = record.Timed ? (long)Math.Ceiling(SimClock.ConvertFromTicks(Math.Max(0L, record.Expires - SimClock.CurrentTicks), TimeUnit.Hours)) : record.Expires;
            long stamp = hour * 64L + Math.Max(0, Math.Min(63, record.Uses));
            string text;
            long seen;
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

        // Days and hours, rounded up to the next hour so a live enchantment never reads as zero.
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

        // Name, placement-dependent type and remaining life, in that order.
        internal static string Describe(GameObject obj)
        {
            StringBuilder text = new StringBuilder();
            foreach (EnchantmentRecord record in EnchantmentRuntime.On(obj))
            {
                if (record.Timed && record.Expires <= SimClock.CurrentTicks) continue;
                if (text.Length > 0) text.Append('\n');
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
            affordable = quote.Affordable(MagicCasters.AvailablePower(actor, rules), rules.Capacity);
            ingredients = inventory.For(recipe.IngredientIds);
            SpellKnowledgeSkill learned = SpellKnowledge.Read(actor.SimDescription, false);
            unlocked = learned != null && learned.KnowsEnchantment(recipe.Id) && recipe.Tier <= EnchantmentCatalog.UnlockedTier(perks);
            hasIngredients = inventory.Pick(recipe.IngredientIds) != null;
            compatible = EnchantingRules.Compatible(actor, target, recipe);
        }

        // Ingredient filtering is independent of temporary power, suppression and object capacity.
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

        // Requirement labels stay neutral; ingredient names show whether the required item is owned.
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

    // A row standing for something already enchanted: one record, or one of the Fairy's enchanted objects.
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
            // The simulator is paused during the modal. Snapshot inventory and eligibility once;
            // changing filters only selects from these rows and never rescans the lot or inventory.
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
            PerkRecord perks = FairyProgressStore.Ledger.ReadCommitted(actor.SimDescription.SimDescriptionId);
            CastingRules rules = MagicCasters.ReadRules(actor);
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
            foreach (EnchantmentSlot slot in FairyEnchantments.Slots(actor.SimDescription)) if (slot.Group == group) return true;
            return false;
        }

        // At the limit, the Fairy picks one enchanted object to let go of; it need not be nearby or even in this world.
        // The release itself waits until the new enchantment succeeds, so cancelling keeps everything as it was.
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
                if (slot.Expires > 0L && slot.Expires <= now) continue;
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
}
