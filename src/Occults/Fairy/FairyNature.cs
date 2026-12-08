namespace SupernaturalExpanded.Journal
{
    using System;
    using System.Collections.Generic;
    using Sims3.Gameplay.Abstracts;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.Core;
    using Sims3.Gameplay.Interactions;
    using Sims3.Gameplay.Objects;
    using Sims3.Gameplay.Objects.FoodObjects;
    using Sims3.Gameplay.Objects.Gardening;
    using Sims3.SimIFace;

    internal static class ManifestSeedRules
    {
        internal static bool Allowed(PlantRarity rarity)
        { return rarity == PlantRarity.Common || rarity == PlantRarity.Uncommon || rarity == PlantRarity.Rare; }
        // Base Magical Power by rarity, about x1.8 per tier; perks and Fairy Dust discount it as usual.
        internal static float Cost(PlantRarity rarity)
        { return rarity == PlantRarity.Common ? 15f : rarity == PlantRarity.Uncommon ? 27f : 50f; }
        internal static uint RarityColor(PlantRarity rarity)
        { return rarity == PlantRarity.Common ? 0xFF207A35u : rarity == PlantRarity.Uncommon ? 0xFF245FC4u : 0xFFC62828u; }
        private static bool Readable(string text)
        { return !String.IsNullOrEmpty(text) && text.Trim().Length > 0 && !text.StartsWith("Gameplay/", StringComparison.OrdinalIgnoreCase); }
        internal static string DisplayName(string seedName, string ingredientName, string plantName)
        {
            if (Readable(seedName)) return seedName.Trim();
            if (Readable(ingredientName)) return JournalText.Format("Arcana.Fairy.Seed.NameFallback", ingredientName.Trim());
            if (Readable(plantName)) return JournalText.Format("Arcana.Fairy.Seed.NameFallback", plantName.Trim());
            return JournalText.Get("Arcana.Fairy.Seed.GenericName");
        }
    }

    internal static class FairySeeds
    {
        internal static List<IngredientData> Candidates()
        {
            List<IngredientData> result = new List<IngredientData>();
            // The picker includes installed seeds from every world. Special and
            // opportunity-locked plants remain excluded; no objects are spawned
            // just to populate the list.
            foreach (IngredientData data in IngredientData.GetAllSeedsUnlimited())
            {
                if (data == null || data.IsAbstract || data.IsMushrooms || !GameUtils.IsInstalled(data.RequiredDataVersion)) continue;
                PlantDefinition plant = PlantDefinition.GetPlantDefinition(data.PlantName);
                if (plant == null || plant.LimitedAvailability || !ManifestSeedRules.Allowed(plant.Rarity)) continue;
                result.Add(data);
            }
            return result;
        }
        internal static bool Available() { return Candidates().Count > 0; }
        internal static float Cost(IngredientData seed)
        {
            PlantDefinition plant = seed == null ? null : PlantDefinition.GetPlantDefinition(seed.PlantName);
            return ManifestSeedRules.Cost(plant == null ? PlantRarity.Rare : plant.Rarity);
        }
        internal static bool CreateOne(Sim actor, IngredientData selected)
        {
            if (selected == null || !Candidates().Contains(selected)) return false;
            Ingredient seed = Ingredient.Create(selected, Quality.VeryNice, true, PlayerDisclosure.Exposed);
            if (seed != null && !seed.IsSeed) { seed.Destroy(); return false; }
            return Store(actor, seed);
        }
        internal static bool Store(Sim actor, Ingredient seed)
        {
            if (seed == null) return false;
            bool kept = false;
            try
            {
                kept = actor != null && actor.Inventory != null && actor.Inventory.TryToAdd(seed);
                return kept;
            }
            finally { if (!kept) seed.Destroy(); }
        }
    }

    internal sealed class ManifestSeedChoice : IAbilityChoice, IAbilityChoiceMetadata
    {
        private readonly Sim actor;
        internal readonly IngredientData Seed;
        private readonly PlantDefinition plant;
        internal ManifestSeedChoice(Sim actor, IngredientData data)
        { this.actor = actor; Seed = data; plant = PlantDefinition.GetPlantDefinition(data.PlantName); }
        public string Name { get { return ManifestSeedRules.DisplayName(plant.SeedName, Seed.Name, plant.Name); } }
        public string ColumnKey { get { return "Arcana.Fairy.Seed.Rarity"; } }
        public string Value { get { return PlantHelper.GetPlantRarityLocalizedString(plant.Rarity); } }
        public uint Color { get { return ManifestSeedRules.RarityColor(plant.Rarity); } }
        public string Body { get { return String.IsNullOrEmpty(plant.PlantDescription)
            ? JournalText.Format("Arcana.Fairy.Seed.Description", plant.Name) : plant.PlantDescription; } }
        public string Benefit
        {
            get
            {
                CostQuote quote; bool affordable = Quote(out quote);
                return JournalText.Format(affordable ? "Arcana.Fairy.Seed.Benefit" : "Arcana.Fairy.Seed.BenefitUnaffordable",
                    MagicCostRules.Number(quote.Upfront));
            }
        }
        private bool Quote(out CostQuote quote)
        {
            CastingRules rules = MagicCasters.ReadRules(actor);
            quote = FairyCosts.Execution(actor, rules, FairyAbilityCatalog.Find(ManifestSeed.PowerId).WithCost(FairySeeds.Cost(Seed)));
            return quote.Affordable(MagicCasters.AvailablePower(actor, rules), rules.Capacity);
        }
        public Sims3.UI.UIImage Icon
        {
            get
            {
                Sims3.UI.UIImage image = Sims3.UI.UIUtils.GetUIImageFromThumbnailKey(Seed.GetThumbnailKey(ThumbnailSize.Large));
                if (image == null) image = Sims3.UI.UIUtils.GetUIImageFromThumbnailKey(plant.GetThumbnailIcon());
                return image ?? Sims3.UI.UIManager.LoadUIImage(OccultActionIcons.For(actor));
            }
        }
        public string Description { get { return Body; } }
        public ResourceKey ImageKey { get { return ResourceKey.kInvalidResourceKey; } }
        public int Price { get { return 0; } }
        public bool HideIfDisabled { get { return false; } }
        public Sims3.UI.Hud.LifetimeRewardCategories LifetimeRewardCategory { get { return Sims3.UI.Hud.LifetimeRewardCategories.All; } }
        public bool IsSameAs(Sims3.UI.Hud.IUIRewardTrait other) { return Object.ReferenceEquals(this, other); }
        public bool IsTraitDisabled() { CostQuote quote; return !Quote(out quote); }
        public bool HasRequiredChip(out string name) { name = String.Empty; return false; }
        internal static IngredientData Choose(Sim actor)
        {
            List<IAbilityChoice> choices = new List<IAbilityChoice>();
            foreach (IngredientData data in FairySeeds.Candidates()) choices.Add(new ManifestSeedChoice(actor, data));
            ManifestSeedChoice selected = AbilityChoiceDialog.Show(choices, "Arcana.Fairy.Ability.manifest_seed.Name", "Arcana.Fairy.Seed.Column",
                "Arcana.Fairy.Seed.Accept", null) as ManifestSeedChoice;
            return selected == null ? null : selected.Seed;
        }
    }

    public sealed class ManifestSeed : Interaction<Sim, Sim>
    {
        internal const string PowerId = "manifest_seed";
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private FairyConjuration presentation;

        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        protected override bool Run()
        {
            CostQuote quote;
            if (Actor != Target || Interrupted || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)
                || Actor.Inventory == null || !FairySeeds.Available()) return false;
            bool entered = false, updating = false, committed = false;
            try
            {
                presentation = FairyConjuration.Acquire(Actor, FairyConjuration.SeedGraphFor(Actor));
                if (presentation == null) return false;
                mCurrentStateMachine = presentation.Graph;
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
                presentation.Begin();
                IngredientData selected = ManifestSeedChoice.Choose(Actor);
                if (selected == null || Interrupted) return false;
                FairyAbility priced = FairyAbilityCatalog.Find(PowerId).WithCost(FairySeeds.Cost(selected));
                if (!FairyPowerGate.Ready(Actor, Target, priced, out quote)) return false;
                presentation.Finish();
                // Animations and the picker yield: recheck access and the chosen seed's
                // discounted price before creating it or spending power/dust.
                if (Interrupted || !FairyPowerGate.Ready(Actor, Target, priced, out quote)
                    || !FairySeeds.CreateOne(Actor, selected)) return false;
                FairyPowerGate.Commit(Actor, priced, quote);
                committed = true;
                return true;
            }
            finally
            {
                try
                {
                    try { if (updating) EndCommodityUpdates(committed); }
                    finally { if (entered) StandardExit(); }
                }
                finally { ReleasePresentation(); }
            }
        }
        private bool Interrupted
        { get { return Cancelled || Actor == null || Actor.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default); } }
        private void ReleasePresentation()
        {
            FairyConjuration old = presentation; presentation = null; mCurrentStateMachine = null;
            if (old != null) old.Dispose();
        }
        public override void Cleanup()
        { try { ReleasePresentation(); } finally { base.Cleanup(); } }

        public sealed class Definition : InteractionDefinition<Sim, Sim, ManifestSeed>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == null || actor != target || actor.IsSleeping || !actor.InWorld || actor.Inventory == null
                    || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (FairySeeds.Available()) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Seed.Unavailable"));
                return false;
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System;
    using Sims3.Gameplay.Abstracts;
    using Sims3.Gameplay.ActorSystems;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.Interactions;
    using Sims3.SimIFace;

    internal static class ElfshotIllness
    {
        internal const float Hours = 6f;
        internal const float DrainPerHour = 10f;
        internal static readonly BuffNames Id = FairyMoodlets.Id("Elfshot");
        private static readonly CommodityKind[] Needs = { CommodityKind.Hunger, CommodityKind.Bladder,
            CommodityKind.Energy, CommodityKind.Hygiene, CommodityKind.Fun };
        internal static bool ValidTarget(Sim actor, Sim target)
        { return actor != target && FairyPowerGate.Human(target) && target.SimDescription.ChildOrAbove
            && !target.SimDescription.IsDead && target.InWorld && target.Motives != null; }
        // Native buff timeout persists the illness across save/load. Never replay missed
        // time or drive a need below neutral: this curse itself cannot cause starvation.
        internal static float Drain(float value, float minutes)
        { return Math.Min(Math.Max(value, 0f), DrainPerHour * Math.Max(0f, Math.Min(5f, minutes)) / 60f); }
        internal static void Upkeep(Sim[] sims, float minutes)
        {
            foreach (Sim sim in sims)
            {
                if (sim == null || sim.HasBeenDestroyed || sim.Motives == null || sim.BuffManager == null
                    || !sim.BuffManager.HasElement(Id) || sim.SimDescription == null || sim.SimDescription.IsDead) continue;
                foreach (CommodityKind kind in Needs)
                {
                    Motive motive = sim.Motives.GetMotive(kind);
                    if (motive == null) continue;
                    float amount = Drain(sim.Motives.GetValue(kind), minutes);
                    if (amount > 0f) sim.Motives.ChangeValue(kind, -amount);
                }
            }
        }
    }

    public sealed class Elfshot : Interaction<Sim, Sim>
    {
        internal const string PowerId = "elfshot";
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private FairyConjuration presentation;
        [Persistable(false)] private bool committed, released;
        public override ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }
        private bool Interrupted { get { return Cancelled || Actor == null || Actor.HasBeenDestroyed
            || Target == null || Target.HasBeenDestroyed || Actor.HasExitReason(ExitReason.Default); } }
        protected override bool Run()
        {
            CostQuote quote;
            if (Interrupted || !ElfshotIllness.ValidTarget(Actor, Target)
                || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)
                || Target.BuffManager.HasElement(ElfshotIllness.Id) || !Actor.RouteToObjectRadius(Target, 2f)
                || !Actor.RouteTurnToFace(Target.Position)) return false;
            bool entered = false, updating = false;
            try
            {
                presentation = FairyConjuration.Acquire(Actor, Actor.SimDescription.TeenOrAbove
                    ? FairyConjuration.ElfshotGraph : FairyConjuration.DustGraph);
                if (presentation == null) return false;
                mCurrentStateMachine = presentation.Graph;
                presentation.Graph.AddOneShotScriptEventHandler(101u, OnRelease);
                presentation.Graph.AddOneShotScriptEventHandler(102u, OnImpact);
                StandardEntry(); entered = true;
                BeginCommodityUpdates(); updating = true;
                presentation.Play();
                // Older engine builds or the native child fallback may not emit script events.
                if (!committed && !Interrupted) Apply();
                return committed;
            }
            finally
            {
                try { try { if (updating) EndCommodityUpdates(committed); } finally { if (entered) StandardExit(); } }
                finally { Release(); }
            }
        }
        private void OnRelease(StateMachineClient sender, IEvent evt)
        {
            if (released || Interrupted) return;
            released = true;
            if (!GameUtils.IsInstalled(ProductVersion.EP5)) return;
            VisualEffect fx = VisualEffect.Create(Target.SimDescription.TeenOrAbove
                ? "ep5UnicornBlessBlackSparklesToAdult" : "ep5UnicornBlessBlackSparklesToChild");
            if (fx == null) return;
            fx.ParentTo(Actor, Sim.FXJoints.RightHand);
            fx.SetTargetObjectAndSlotOrBone(Target, Sim.FXJoints.Head, false);
            fx.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
        }
        private void OnImpact(StateMachineClient sender, IEvent evt) { Apply(); }
        private void Apply()
        {
            CostQuote quote;
            if (committed || Interrupted || !ElfshotIllness.ValidTarget(Actor, Target)
                || Target.BuffManager.HasElement(ElfshotIllness.Id)
                || !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return;
            if (EnchantmentEffects.Resists(Target) || !FairyMoodlets.Give(Target, ElfshotIllness.Id, ElfshotIllness.Hours * 60f)) return;
            committed = true;
            FairyPowerGate.Commit(Actor, PowerId, quote);
            VisualEffect fx = VisualEffect.Create("ep7WandSpellPestilenceHit_main");
            if (fx != null)
            {
                fx.ParentTo(Target, Sim.FXJoints.Pelvis); fx.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
            }
            Target.PlayReaction(ReactionTypes.HeadPain, ReactionSpeed.Immediate);
        }
        private void Release()
        {
            FairyConjuration old = presentation; presentation = null; mCurrentStateMachine = null;
            if (old != null) old.Dispose();
        }
        public override void Cleanup() { try { Release(); } finally { base.Cleanup(); } }
        public sealed class Definition : InteractionDefinition<Sim, Sim, Elfshot>, IHasTraitIcon, IHasMenuPathIcon
        {
            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor == null || actor.IsSleeping || !actor.InWorld || !ElfshotIllness.ValidTarget(actor, target)
                    || !FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip)) return false;
                if (!target.BuffManager.HasElement(ElfshotIllness.Id)) return true;
                tooltip = InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Fairy.Elfshot.AlreadyAffected"));
                return false;
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using System.Collections.Generic;
    using Sims3.Gameplay.ActorSystems;
    using Sims3.Gameplay.Abstracts;
    using Sims3.Gameplay.Actors;
    using Sims3.Gameplay.Autonomy;
    using Sims3.Gameplay.Interactions;
    using Sims3.Gameplay.Utilities;
    using Sims3.SimIFace;

    // The Good Folk's off-world refuge: the Fairy vanishes for up to five Sim hours, recovering like a Genie in the lamp.
    public sealed class EnchantedGrove : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        internal const string PowerId = "enchanted_grove";
        internal const string EndsKey = "grove.ends";
        internal const float StayHours = 5f;
        private static readonly CommodityKind[] Restored = { CommodityKind.Energy, CommodityKind.Hygiene };
        private static readonly float[] Gain = { 21.33f, 15f };
        private static readonly CommodityKind[] Slowed = { CommodityKind.Hunger, CommodityKind.Bladder };
        public static readonly InteractionDefinition Singleton = new Definition();
        [Persistable(false)] private static readonly List<EnchantedGrove> Active = new List<EnchantedGrove>();

        [Persistable(false)] private bool hidden;
        [Persistable(false)] private bool resting;
        [Persistable(false)] private readonly List<MotiveDelta> recovery = new List<MotiveDelta>();

        internal static bool IsResting(Sim sim)
        {
            EnchantedGrove grove = sim == null ? null : sim.CurrentInteraction as EnchantedGrove;
            return grove != null && grove.resting;
        }

        // A Fairy saved in the grove resumes the stay after loading, or reappears if it has ended.
        internal static void Resume(Sim sim)
        {
            SpellKnowledgeSkill state = FairyPower.Read(sim.SimDescription, false);
            if (state == null || state.Timer(EndsKey) == 0 || IsRunning(sim) || sim.InteractionQueue == null) return;
            if (state.Timer(EndsKey) > SimClock.CurrentTicks && !sim.InteractionQueue.HasInteractionOfType(Singleton))
            {
                InteractionInstance resume = Singleton.CreateInstance(sim, sim, new InteractionPriority(InteractionPriorityLevel.UserDirected), false, true);
                if (resume != null && sim.InteractionQueue.AddNext(resume)) return;
            }
            state.SetTimer(EndsKey, 0);
            Show(sim);
        }

        private static bool IsRunning(Sim sim)
        {
            foreach (EnchantedGrove grove in Active) if (grove.Actor == sim) return true;
            return false;
        }

        protected override bool Run()
        {
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, true);
            if (state == null) return false;
            long now = SimClock.CurrentTicks;
            bool resume = state.Timer(EndsKey) > now;
            CostQuote quote;
            if (!resume && !FairyPowerGate.Ready(Actor, Target, PowerId, out quote)) return false;
            StandardEntry(false);
            try
            {
                for (int index = 0; index < Restored.Length; index++)
                    if (Actor.Motives.HasMotive(Restored[index])) recovery.Add(AddMotiveDelta(Restored[index], Gain[index]));
                if (!resume) state.SetTimer(EndsKey, now + SimClock.ConvertToTicks(StayHours, TimeUnit.Hours));
                Active.Add(this);
                hidden = true;
                if (!resume) Actor.FadeOut(true, false);
                Actor.SetHiddenFlags(Actor.GetHiddenFlags() | HiddenFlags.Model);
                resting = true;
                float[] last = new float[Slowed.Length];
                for (int i = 0; i < Slowed.Length; i++) last[i] = Actor.Motives.HasMotive(Slowed[i]) ? Actor.Motives.GetValue(Slowed[i]) : 0f;
                JournalBootstrap.RefreshMeter();
                while (resting && Actor.IsSelectable && !Actor.HasBeenDestroyed && Actor.InWorld && !Actor.HasExitReason(ExitReason.Default)
                    && SimClock.CurrentTicks < state.Timer(EndsKey))
                {
                    Simulator.Sleep(30);
                    for (int i = 0; i < Slowed.Length; i++)
                    {
                        if (!Actor.Motives.HasMotive(Slowed[i])) continue;
                        float value = Actor.Motives.GetValue(Slowed[i]);
                        if (value < last[i]) Actor.Motives.ChangeValue(Slowed[i], (last[i] - value) * 0.5f);
                        last[i] = Actor.Motives.GetValue(Slowed[i]);
                    }
                }
                return true;
            }
            finally
            {
                Release();
                StandardExit(false, false);
            }
        }

        public override void Cleanup()
        {
            try { Release(); }
            finally { base.Cleanup(); }
        }

        private void Release()
        {
            resting = false;
            foreach (MotiveDelta delta in recovery) RemoveMotiveDelta(delta);
            recovery.Clear();
            Active.Remove(this);
            if (!hidden) return;
            hidden = false;
            if (Actor == null || Actor.HasBeenDestroyed) return;
            SpellKnowledgeSkill state = FairyPower.Read(Actor.SimDescription, false);
            if (state != null) state.SetTimer(EndsKey, 0);
            Show(Actor);
            JournalBootstrap.RefreshMeter();
        }

        private static void Show(Sim sim)
        {
            if (sim == null || sim.HasBeenDestroyed) return;
            sim.SetHiddenFlags(sim.GetHiddenFlags() & ~HiddenFlags.Model);
            sim.FadeIn(false, GameObject.kGlobalObjectFadeTime);
        }

        public sealed class Definition : InteractionDefinition<Sim, Sim, EnchantedGrove>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {

            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair) { return FairyPowerGate.Name(PowerId); }
            public override string[] GetPath(bool female) { return FairyVerbs.Root(); }
            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (actor != target || !actor.IsSelectable || actor.IsSleeping || !actor.InWorld) return false;
                SpellKnowledgeSkill state = FairyPower.Read(actor.SimDescription, false);
                if (state != null && state.Timer(EndsKey) > SimClock.CurrentTicks) return !autonomous;
                return FairyPowerGate.Test(actor, target, PowerId, autonomous, ref tooltip);
            }
        }
    }
}
