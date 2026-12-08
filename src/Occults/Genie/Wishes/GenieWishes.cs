namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Objects.Rewards;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.Enums;
    using global::Sims3.UI;

    internal static class GenieWishes
    {
        private static readonly MagicSpell WishSpell = new MagicSpell(4, MagicSpellKind.Spell);

        internal static float SuccessChance(Sim caster, CastingRules rules)
        {
            float needPenalty;
            int empty;
            CastingContext.CountNeeds(caster, out needPenalty, out empty, null);
            float accuracy = rules.Accuracy(WishSpell, rules.InnateAccuracy,
                CastingContext.EmotionPenalty(caster), needPenalty, empty);
            return WishRules.PlayerAccuracy(accuracy, rules.GenieLaw);
        }

        internal static float Cost(Sim genie, WishMode mode)
        {
            SimDescription sim = genie.SimDescription;
            return WishRules.Cost(mode, GeniePower.Get(sim), GeniePower.CapacityOf(sim));
        }

        internal static bool Allowed(Sim actor, Sim target, WishMode mode, ref GreyedOutTooltipCallback tooltip)
        {
            if (WishAging.IsReserved(actor, target))
            {
                tooltip = GenieMenu.SilentUnavailable;
                return false;
            }
            if (mode == WishMode.Lamp)
            {
                bool onCooldown;
                if (!WishLamp.Allowed(target, actor, out onCooldown))
                {
                    if (onCooldown && actor != null)
                        tooltip = InteractionInstance.CreateTooltipCallback(Sims3.Gameplay.Utilities.Localization.LocalizeString(actor.IsFemale,
                            "Gameplay/ActorSystems/OccultGenie/MakeWish:MustWaitTillTomorrow", actor));
                    return false;
                }
                return true;
            }
            if (actor == null || target == null || actor.HasBeenDestroyed || actor.SimDescription == null ||
                !GenieAbilities.IsGenie(actor) || WishLamp.Lamp(actor) != null || !WishEffects.CanReceive(target)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            if (rules.Rank < Rank.HighWitch && !rules.AllPerks) return false;
            switch (mode)
            {
                case WishMode.Own:
                    if (!rules.Counterattack || actor != target) return false;
                    break;
                case WishMode.Other:
                    if (actor == target || !rules.GenieLaw) return false;
                    break;
                default:
                    return false;
            }
            GenieMagicSkill skill = GeniePower.Read(actor.SimDescription, false);
            if (CanPay(mode, rules, skill)) return true;
            tooltip = GenieMenu.SilentUnavailable;
            return false;
        }

        internal static bool CanPay(WishMode mode, CastingRules rules, GenieMagicSkill skill)
        {
            if (skill == null) return false;
            return ResolveMode(mode, rules, skill) == WishMode.Guaranteed ||
                WishRules.OrdinaryAvailable(skill.Power, skill.Capacity, skill.IsExhausted);
        }

        private static WishMode ResolveMode(WishMode mode, CastingRules rules, GenieMagicSkill skill)
        { return WishRules.ResolveMode(mode, skill.Power, rules.LawOfTheLamp, skill.GuaranteeReady, SimClock.CurrentTicks); }

        internal static bool Grant(Sim actor, Sim target, WishKind kind, WishMode mode, WishSelection selection,
            GenieLamp reservedLamp, WishCommitSignal markCommitted)
        {
            GreyedOutTooltipCallback tooltip = null;
            if (!Allowed(actor, target, mode, ref tooltip)) return false;
            Sim genie = mode == WishMode.Lamp ? target : actor;
            Sim wisher = mode == WishMode.Lamp ? actor : target;
            if (mode == WishMode.Lamp && (reservedLamp == null || reservedLamp != WishLamp.Lamp(genie))) return false;
            if (!WishEffects.Eligible(genie, wisher, kind, mode) || !WishEffects.ValidateSelection(wisher, kind, selection)) return false;

            GenieMagicSkill skill = mode == WishMode.Lamp ? null : GeniePower.Read(genie.SimDescription, false);
            CastingRules rules = mode == WishMode.Lamp ? default(CastingRules) : MagicCasters.ReadRules(genie);
            if (skill != null) mode = ResolveMode(mode, rules, skill);
            bool succeeded = WishRules.RequiredSuccess(mode);
            if (mode == WishMode.Other)
            {
                succeeded = WishRules.OrdinarySucceeds(SuccessChance(genie, rules), RandomUtil.GetFloat(100f));
            }
            else if (mode == WishMode.Lamp)
            {
                Relationship relationship = Relationship.Get(wisher, genie, false);
                float liking = relationship == null || relationship.LTR == null ? 0f : relationship.LTR.Liking;
                int mood = wisher.MoodManager == null ? 0 : wisher.MoodManager.MoodValue;
                succeeded = RandomUtil.RandomChance(WishRules.NpcAccuracy(liking, mood));
            }

            SimDescription selectedPerson = selection.Lover != null ? selection.Lover.SimDescription
                : selection.Grave == null ? null : selection.Grave.DeadSimsDescription;
            string person = selectedPerson == null ? string.Empty : selectedPerson.FirstName;
            int before = wisher.Household == null ? 0 : wisher.Household.FamilyFunds;
            bool scandal = kind == WishKind.Fame && wisher.CelebrityManager.Level > 0;
            if (succeeded && kind == WishKind.Youth)
            {
                return WishAging.QueueYouth(actor, genie, wisher, mode, reservedLamp);
            }
            WishCommit commit = new WishCommit(delegate
            {
                markCommitted();
                Pay(actor, genie, wisher, kind, mode, reservedLamp, skill, succeeded);
            });
            try
            {
                if (!WishEffects.Apply(genie, wisher, kind, succeeded, selection, commit) && !commit.Applied)
                    SpellKnowledge.Notify(actor, "Arcana.Genie.Wishes.Unavailable");
                return commit.Applied;
            }
            finally
            {
                if (commit.Applied)
                    AfterCommit(actor, genie, wisher, kind, mode, skill, succeeded, scandal, person,
                        kind == WishKind.MoreWishes && reservedLamp != null ? reservedLamp.mRemainingWishes :
                        wisher.Household == null ? 0 : wisher.Household.FamilyFunds - before);
            }
        }

        internal static void Pay(Sim actor, Sim genie, Sim wisher, WishKind kind, WishMode mode, GenieLamp lamp,
            GenieMagicSkill skill, bool succeeded)
        {
            if (mode == WishMode.Lamp)
            {
                WishLamp.Commit(lamp, genie, wisher, kind, succeeded);
                return;
            }
            skill.Power = 0f;
            if (mode == WishMode.Guaranteed) skill.GuaranteeReady = WishState.After(WishRules.GuaranteeHours);
            else skill.ExhaustEnds = WishState.After(CastingRules.ExhaustionDays * 24f);
        }

        internal static void AfterCommit(Sim actor, Sim genie, Sim wisher, WishKind kind, WishMode mode,
            GenieMagicSkill skill, bool succeeded, bool scandal, string person, int amount)
        {
            try
            {
                if (skill != null)
                {
                    WishBuffs.SyncExhaustion(genie, skill);
                    JournalBootstrap.RefreshMeter();
                }
                if (mode != WishMode.Lamp) JournalSounds.Play("sting_make_wish");
                WishFeedback.Result(actor, wisher, kind, succeeded, scandal, person, amount);
            }
            finally
            {
                if (mode == WishMode.Own) WishFate.Apply(genie, WishFate.Select(RandomUtil.GetFloat(100f)));
            }
        }

        internal static void GiveMoodlet(Sim sim, BuffNames buff, float hours)
        {
            if (sim == null || sim.BuffManager == null) return;
            BuffInstance applied = sim.BuffManager.GetElement(buff);
            if (applied == null && LuckMoodlet.Covers(buff))
            {
                LuckMoodlet.Add(sim, buff, hours * 60f, Origin.FromGenie);
                return;
            }
            sim.BuffManager.AddElement(buff, Origin.FromGenie);
            applied = sim.BuffManager.GetElement(buff);
            if (applied != null) applied.TimeoutCount = hours * 60f;
        }

    }

    [Persistable]
    public sealed class GrantWish : Interaction<Sim, Sim>
    {
        public override Sims3.SimIFace.ThumbnailKey GetIconKey() { return OccultActionIcons.Thumbnail(Actor); }

        public static readonly InteractionDefinition[] Singletons =
        {
            new Definition(WishMode.Other), new Definition(WishMode.Own)
        };
        public static readonly InteractionDefinition LampSingleton = new Definition(WishMode.Lamp);
        private bool committed;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null || !definition.UsePicker || !WishRules.IsMenuMode(definition.Mode) || committed) return false;
            GreyedOutTooltipCallback tooltip = null;
            if (!GenieWishes.Allowed(Actor, Target, definition.Mode, ref tooltip)) return false;
            Sim genie = definition.Mode == WishMode.Lamp ? Target : Actor;
            Sim wisher = definition.Mode == WishMode.Lamp ? Actor : Target;
            using (WishReservation reservation = WishReservation.TryAcquire(genie.SimDescription.SimDescriptionId, wisher.SimDescription.SimDescriptionId))
            {
                if (reservation == null) return false;
                return RunReserved(definition.Mode, genie, wisher);
            }
        }

        private bool RunReserved(WishMode mode, Sim genie, Sim wisher)
        {
            GenieLamp lamp = mode == WishMode.Lamp ? WishLamp.Lamp(genie) : null;
            GenieWishChoice choice = GenieWishDialog.Show(genie, wisher, mode);
            if (choice == null || choice.IsDisabled()) return false;
            WishKind kind = choice.Kind;
            if (!WishEffects.Eligible(genie, wisher, kind, mode)) return false;
            WishSelection selection = WishEffects.Select(wisher, kind);
            if (selection == null || Actor.HasExitReason(ExitReason.Default)) return false;
            bool entry = false;
            bool synced = false;
            bool updates = false;
            WishParticipant participant = null;
            Sims3.Gameplay.Gameflow.Singleton.DisableSave(this, "Gameplay/ActorSystems/OccultGenie/MakeWish:InteractionName");
            try
            {
                if (Actor != Target)
                {
                    participant = WishParticipant.Singleton.CreateInstance(Actor, Target, GetPriority(), Autonomous, CancellableByPlayer) as WishParticipant;
                    if (participant == null) return false;
                    participant.ApproachGenie = mode != WishMode.Lamp;
                    LinkedInteractionInstance = participant;
                    if (!Target.InteractionQueue.AddNext(participant)) return false;
                    if (!StartSync(true, false, null, 0f, false)) return false;
                    synced = true;
                    Actor.LoopIdle();
                    if (mode == WishMode.Lamp && !WishRendezvous.Approach(Actor, Target)) return false;
                    Actor.SynchronizationLevel = Sim.SyncLevel.Routed;
                    if (!Actor.WaitForSynchronizationLevelWithSim(Target, Sim.SyncLevel.Committed, 60f)) return false;
                    Actor.SynchronizationLevel = Sim.SyncLevel.Committed;
                }
                if (!WishEffects.Eligible(genie, wisher, kind, mode) || !WishEffects.ValidateSelection(wisher, kind, selection)) return false;
                StandardEntry(); entry = true;
                BeginCommodityUpdates(); updates = true;
                if (Actor != Target && !Actor.RouteTurnToFace(Target.Position)) return false;
                AnimateWish(mode, kind, genie, wisher);
                if (Actor.HasExitReason(ExitReason.Default) || wisher.HasExitReason(ExitReason.Default)) return false;
                return GenieWishes.Grant(Actor, Target, kind, mode, selection, lamp, delegate { committed = true; });
            }
            catch (ResetException) { throw; }
            catch (Exception error)
            {
                if (!WishRules.Concealed(kind)) JournalBootstrap.Report("Granting Genie wish", error);
                if (!committed) SpellKnowledge.Notify(Actor, "Arcana.Genie.Wishes.Unavailable");
                return committed;
            }
            finally
            {
                try
                {
                    if (participant != null)
                    {
                        if (synced)
                        {
                            FinishLinkedInteraction(true);
                            if (Simulator.CheckYieldingContext(false)) WaitForSyncComplete(10f);
                        }
                        else if (Target != null && Target.InteractionQueue != null)
                            Target.InteractionQueue.CancelInteraction(participant, false);
                    }
                }
                finally
                {
                    try
                    {
                        if (synced) Actor.ClearSynchronizationData();
                        if (updates) EndCommodityUpdates(committed);
                        if (entry) StandardExit();
                    }
                    finally
                    {
                        Sims3.Gameplay.Gameflow.Singleton.EnableSave(this);
                    }
                }
            }
        }

        private void AnimateWish(WishMode mode, WishKind kind, Sim genie, Sim wisher)
        {
            GenieWishTypes native;
            if (mode == WishMode.Lamp && GenieWishDialog.TryNativeAnimation(kind, wisher.HasTrait(TraitNames.Evil), out native))
            {
                EnterStateMachine("MakeWish", "Enter", "x", "y");
                SetParameter("WishType", native);
                AnimateSim("Exit");
                return;
            }
            genie.PlaySoloAnimation("a_genie_clap_x", true, ProductVersion.EP6);
            if (Actor.HasExitReason(ExitReason.Default)) return;
            VisualEffect effect = VisualEffect.Create("ep6GenieAppearSmoke_main");
            if (effect == null) return;
            effect.SetPosAndOrient(wisher.Position, Vector3.UnitX, Vector3.UnitZ);
            effect.SubmitOneShotEffect(VisualEffect.TransitionType.SoftTransition);
        }

        public override void Cleanup()
        {
            Sims3.Gameplay.Gameflow.Singleton.EnableSave(this);
            base.Cleanup();
        }

        [Persistable, DoesntRequireTuning]
        public sealed class Definition : InteractionDefinition<Sim, Sim, GrantWish>, Sims3.Gameplay.Interactions.IHasTraitIcon, Sims3.Gameplay.Interactions.IHasMenuPathIcon
        {

            public Sims3.SimIFace.ResourceKey GetTraitIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }
            public Sims3.SimIFace.ResourceKey GetPathIcon(Sims3.Gameplay.Actors.Sim sim, Sims3.Gameplay.Abstracts.GameObject target) { return OccultActionIcons.For(sim); }

            internal WishKind Kind = WishKind.Fortune;
            internal WishMode Mode;
            internal bool UsePicker;
            public Definition() { }
            internal Definition(WishMode mode) { Mode = mode; UsePicker = true; }

            protected override string GetInteractionName(Sim actor, Sim target, InteractionObjectPair pair)
            {
                if (Mode == WishMode.Lamp)
                {
                    GenieLamp lamp = WishLamp.Lamp(target);
                    return lamp == null ? JournalText.Get("Arcana.Genie.Wish.Dialog.MakeWish") : lamp.GetMakeWishInteractionName();
                }
                if (Mode == WishMode.Own) return JournalText.Get("Arcana.Genie.Wish.Menu.Own");
                return JournalText.Get("Arcana.Genie.Wish.Menu.Other");
            }

            public override string[] GetPath(bool female)
            {
                if (Mode == WishMode.Lamp) return new string[0];
                return new[] { GenieMenu.Root(female) };
            }

            protected override bool Test(Sim actor, Sim target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                if (autonomous || !UsePicker || !WishRules.IsMenuMode(Mode) || !GenieWishes.Allowed(actor, target, Mode, ref tooltip)) return false;
                Sim genie = Mode == WishMode.Lamp ? target : actor;
                Sim wisher = Mode == WishMode.Lamp ? actor : target;
                return GenieWishDialog.HasAvailable(genie, wisher, Mode);
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.Enums;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    internal static class GenieMenu
    {
        // A callback keeps a failed item visible in the stock pie menu.
        internal static readonly GreyedOutTooltipCallback SilentUnavailable = delegate { return string.Empty; };

        internal static string Root(bool female)
        {
            return SelectRoot(OccultGenie.CleanSim.Singleton.GetPath(female), JournalText.Get("Arcana.Genie.Menu"));
        }

        internal static string SelectRoot(string[] nativePath, string fallback)
        { return nativePath != null && nativePath.Length > 0 && !string.IsNullOrEmpty(nativePath[0]) ? nativePath[0] : fallback; }
    }

    internal static class GenieWishMenu
    {
        [Persistable(false)] private static InteractionDefinition originalLampWish;

        internal static void Prepare()
        {
            FieldInfo field = typeof(OccultGenie.MakeWish).GetField("Singleton", BindingFlags.Public | BindingFlags.Static);
            if (field == null) throw new InvalidOperationException("Missing native MakeWish singleton.");
            InteractionDefinition current = field.GetValue(null) as InteractionDefinition;
            if (current == GrantWish.LampSingleton) return;
            if (current == null || current.GetType().DeclaringType != typeof(OccultGenie.MakeWish)) return;
            originalLampWish = current;
            field.SetValue(null, GrantWish.LampSingleton);
        }

        internal static void Restore()
        {
            FieldInfo field = typeof(OccultGenie.MakeWish).GetField("Singleton", BindingFlags.Public | BindingFlags.Static);
            if (originalLampWish != null && field != null && field.GetValue(null) == GrantWish.LampSingleton)
                field.SetValue(null, originalLampWish);
            originalLampWish = null;
        }

        internal static bool IsLampWish(InteractionDefinition definition)
        {
            GrantWish.Definition arcana = definition as GrantWish.Definition;
            return arcana != null ? arcana.Mode == WishMode.Lamp : definition != null &&
                (definition == originalLampWish || definition.GetType().DeclaringType == typeof(OccultGenie.MakeWish));
        }

        internal static void Install(Sim sim)
        {
            if (sim == null) return;
            sim.Interactions.RemoveAll(delegate(InteractionObjectPair pair)
            { return pair.InteractionDefinition is GrantWish.Definition || originalLampWish != null && IsLampWish(pair.InteractionDefinition); });
            foreach (InteractionDefinition definition in GrantWish.Singletons) sim.AddInteraction(definition, true);
            if (originalLampWish != null) sim.AddInteraction(GrantWish.LampSingleton, true);
        }
    }

    internal sealed class GenieWishChoice : IGenieWish
    {
        internal readonly WishKind Kind;
        private readonly string name;
        private readonly string description;
        internal readonly string NativeIcon;
        private readonly bool disabled;

        internal GenieWishChoice(WishKind kind, string title, string details, string nativeIcon, bool disabled)
        { Kind = kind; name = title; description = details; NativeIcon = nativeIcon; this.disabled = disabled; }

        public string GetWishName() { return name; }
        public string GetWishDescription() { return description; }
        public bool IsDisabled() { return disabled; }
        public ResourceKey PrimaryIconKey
        {
            get
            {
                ResourceKey key = ResourceKey.CreatePNGKey(NativeIcon, ResourceUtils.ProductVersionToGroupId(ProductVersion.EP6));
                if (!World.ResourceExists(key)) key.GroupId = 0u;
                return key;
            }
        }
    }

    internal static class GenieWishDialog
    {
        internal static GenieWishChoice Show(Sim genie, Sim wisher, WishMode mode)
        {
            List<IGenieWish> choices = Build(genie, wisher, mode);
            return choices.Count == 0 ? null : GenieWishSelectionDialog.Show(choices) as GenieWishChoice;
        }

        internal static List<IGenieWish> Build(Sim genie, Sim wisher, WishMode mode)
        {
            List<IGenieWish> choices = new List<IGenieWish>();
            foreach (WishDefinition entry in WishCatalog.All)
            {
                if (!WishRules.CanOffer(entry, GameUtils.IsInstalled(entry.Product), mode == WishMode.Lamp)) continue;
                bool evil = wisher.HasTrait(TraitNames.Evil);
                bool disabled = !WishEffects.Eligible(genie, wisher, entry.Kind, mode);
                if (disabled && (mode != WishMode.Lamp || NativeName(entry.Kind, evil) == null)) continue;
                string name = DisplayName(entry, evil, wisher.IsFemale);
                string description = disabled ? JournalText.Get("Arcana.Genie.Wishes.Unavailable")
                    : Description(entry.Kind, evil, wisher.IsFemale);
                choices.Add(new GenieWishChoice(entry.Kind, name, description, Icon(entry.Kind, evil), disabled));
            }
            return choices;
        }

        internal static string DisplayName(WishDefinition entry, bool evil, bool female)
        {
            string nativeName = NativeName(entry.Kind, evil);
            if (nativeName != null)
                return Localization.LocalizeString(female, "Gameplay/ActorSystems/OccultGenie/MakeWish:" + nativeName);
            switch (entry.Kind)
            {
                case WishKind.CheatDeath: return JournalText.Get("Arcana.Genie.Wish.Dialog.CheatDeath");
                case WishKind.Youth: return JournalText.Get("Arcana.Genie.Wish.Dialog.Youth");
                case WishKind.Fame: return JournalText.Get("Arcana.Genie.Wish.Dialog.Fame");
                default: return JournalText.Get(entry.NameKey);
            }
        }

        internal static string NativeDescriptionName(WishKind kind, bool evil)
        {
            string name = NativeName(kind, evil);
            return name == null ? null : name.Substring(0, name.Length - 4) + "Description";
        }

        internal static string Description(WishKind kind, bool evil, bool female)
        {
            string name = NativeName(kind, evil);
            if (name != null)
                return new OccultGenie.GenieWishInstance(name, NativeDescriptionName(kind, evil), null, false, female).GetWishDescription();
            switch (kind)
            {
                case WishKind.CheatDeath: return JournalText.Get("Arcana.Genie.Wish.Dialog.Description.CheatDeath");
                case WishKind.Youth: return JournalText.Get("Arcana.Genie.Wish.Dialog.Description.Youth");
                case WishKind.Fame: return JournalText.Get("Arcana.Genie.Wish.Dialog.Description.Fame");
                default: return string.Empty;
            }
        }

        internal static bool HasAvailable(Sim genie, Sim wisher, WishMode mode)
        {
            foreach (WishDefinition entry in WishCatalog.All)
                if (WishEffects.Eligible(genie, wisher, entry.Kind, mode)) return true;
            return false;
        }

        internal static string NativeName(WishKind kind, bool evil)
        {
            switch (kind)
            {
                case WishKind.Fortune: return "FortuneName";
                case WishKind.WorldPeace: return evil ? "WorldMiseryName" : "WorldPeaceName";
                case WishKind.Resurrect: return "RaiseDeadName";
                case WishKind.MoreWishes: return "MoreWishesName";
                case WishKind.Love: return "MakeSimLoveMeName";
                case WishKind.LongLife: return "LongLifeName";
                case WishKind.LargeFamily: return "LargeFamilyName";
                case WishKind.Happiness: return "HappinessName";
                case WishKind.Beauty: return "BeautyName";
                case WishKind.FreeGenie: return "FreeGenieName";
                default: return null;
            }
        }

        internal static bool TryNativeAnimation(WishKind kind, bool evil, out GenieWishTypes animation)
        {
            switch (kind)
            {
                case WishKind.Fortune: animation = GenieWishTypes.Fortune; return true;
                case WishKind.Beauty: animation = GenieWishTypes.Beauty; return true;
                case WishKind.LongLife: animation = GenieWishTypes.LongLife; return true;
                case WishKind.Happiness: animation = GenieWishTypes.Happiness; return true;
                case WishKind.LargeFamily: animation = GenieWishTypes.LargeFamily; return true;
                case WishKind.Love: animation = GenieWishTypes.Love; return true;
                case WishKind.WorldPeace: animation = evil ? GenieWishTypes.WorldMisery : GenieWishTypes.WorldPeace; return true;
                case WishKind.FreeGenie: animation = GenieWishTypes.FreeGenie; return true;
                case WishKind.MoreWishes: animation = GenieWishTypes.MoreWishes; return true;
                default:
                    animation = default(GenieWishTypes);
                    return false;
            }
        }

        internal static string Icon(WishKind kind, bool evil)
        {
            string nativeName = NativeName(kind, evil);
            if (nativeName == null)
                nativeName = kind == WishKind.CheatDeath ? "RaiseDeadName" : kind == WishKind.Youth ? "LongLifeName"
                    : kind == WishKind.Fame ? "BeautyName" : "HappinessName";
            return "w_genieWish_" + nativeName;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.SimIFace;

    internal enum WishKind
    {
        // Vitality, Heart and Success are reserved for old saves.
        Fortune = 0, Vitality = 1, Heart = 2, WorldPeace = 3, Resurrect = 4, MoreWishes = 5,
        Love = 6, LongLife = 7, LargeFamily = 8, Happiness = 9, Beauty = 10, FreeGenie = 11,
        CheatDeath = 12, Youth = 13, Success = 14, Fame = 15
    }

    internal enum WishMode
    {
        Other,
        Guaranteed,
        Own,
        Lamp
    }

    internal sealed class WishDefinition
    {
        internal readonly WishKind Kind;
        internal readonly string NameKey;
        internal readonly ProductVersion Product;
        internal readonly bool LampOnly;

        internal WishDefinition(WishKind kind, string name, ProductVersion product, bool lampOnly)
        {
            Kind = kind; NameKey = name; Product = product; LampOnly = lampOnly;
        }
    }

    internal static class WishCatalog
    {
        internal static readonly WishDefinition[] All =
        {
            new WishDefinition(WishKind.WorldPeace, "Arcana.Genie.Wishes.WorldPeace.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Resurrect, "Arcana.Genie.Wishes.Resurrect.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.MoreWishes, "Arcana.Genie.Wishes.MoreWishes.Name", ProductVersion.EP6, true),
            new WishDefinition(WishKind.Love, "Arcana.Genie.Wishes.Love.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.LongLife, "Arcana.Genie.Wishes.LongLife.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.LargeFamily, "Arcana.Genie.Wishes.LargeFamily.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Happiness, "Arcana.Genie.Wishes.Happiness.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Fortune, "Arcana.Genie.Wishes.Fortune.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Beauty, "Arcana.Genie.Wishes.Beauty.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.FreeGenie, "Arcana.Genie.Wishes.FreeGenie.Name", ProductVersion.EP6, true),
            new WishDefinition(WishKind.CheatDeath, "Arcana.Genie.Wishes.CheatDeath.Name", ProductVersion.EP6, false),
            new WishDefinition(WishKind.Youth, "Arcana.Genie.Wishes.Youth.Name", ProductVersion.EP4, false),
            new WishDefinition(WishKind.Fame, "Arcana.Genie.Wishes.Fame.Name", ProductVersion.EP3, false)
        };

        internal static WishDefinition Find(WishKind kind)
        {
            foreach (WishDefinition entry in All) if (entry.Kind == kind) return entry;
            return null;
        }
    }

    internal static class WishRules
    {
        internal const int Fortune = CastingRules.WishFortune;
        internal const float CheatDeathInitialChance = 90f;
        internal const float CareerPenalty = 20f;

        internal static int RepossessionCredit(int debtBefore, int debtAfter, int value)
        {
            int deducted = Math.Min(debtBefore, Math.Max(0, value));
            return debtAfter == debtBefore - deducted ? deducted : 0;
        }

        internal static float DeathChance(int escapes)
        { return Math.Max(0f, CheatDeathInitialChance - 10f * Math.Max(0, escapes)); }

        internal static int MoreWishesDelta(bool success, bool extra)
        { return success ? (extra ? 1 : 0) : -1; }

        internal const float GuaranteeHours = 7f * 24f;
        internal const float MaximumAccuracy = 95f;
        internal const float RomanceMinLiking = -100f;

        internal static bool GuaranteeAvailable(float power, bool ownsPerk, long ready, long now)
        { return ownsPerk && power > 0f && ready <= now; }

        internal static bool OrdinaryAvailable(float power, float capacity, bool exhausted)
        { return !exhausted && capacity > 0f && power >= capacity; }

        internal static float Cost(WishMode mode, float power, float capacity)
        {
            if (mode == WishMode.Lamp) return 0f;
            return mode == WishMode.Guaranteed ? power : capacity;
        }

        internal static float PlayerAccuracy(float accuracy, bool genieLaw)
        { return Math.Max(0f, Math.Min(MaximumAccuracy, accuracy + (genieLaw ? CastingRules.GenieLawWishBonus : 0f))); }

        internal static float NpcAccuracy(float liking, int mood)
        {
            int moodBonus = mood < -50 ? -10 : mood < -10 ? -5 : mood < 10 ? 0 : mood < 75 ? 5 : 10;
            float relationship = 0.2f * Math.Max(-100f, Math.Min(100f, liking));
            return Math.Max(40f, Math.Min(MaximumAccuracy, 70f + relationship + moodBonus));
        }

        internal static bool Concealed(WishKind kind)
        { return kind == WishKind.Love || kind == WishKind.Happiness || kind == WishKind.CheatDeath; }

        internal static bool RequiredSuccess(WishMode mode)
        { return mode == WishMode.Own || mode == WishMode.Guaranteed; }

        internal static bool IsMenuMode(WishMode mode)
        { return mode == WishMode.Other || mode == WishMode.Own || mode == WishMode.Lamp; }

        internal static WishMode ResolveMode(WishMode mode, float power, bool ownsPerk, long ready, long now)
        { return mode == WishMode.Other && GuaranteeAvailable(power, ownsPerk, ready, now) ? WishMode.Guaranteed : mode; }

        internal static bool OrdinarySucceeds(float accuracy, float roll)
        { return roll < accuracy; }

        internal static string FailureKey(WishKind kind, bool scandal)
        {
            switch (kind)
            {
                case WishKind.WorldPeace: return "Arcana.Genie.Wish.Failure.World";
                case WishKind.Resurrect: return "Arcana.Genie.Wish.Failure.Resurrect";
                case WishKind.MoreWishes: return "Arcana.Genie.Wish.Failure.More";
                case WishKind.LongLife: return "Arcana.Genie.Wish.Failure.LongLife";
                case WishKind.LargeFamily: return "Arcana.Genie.Wish.Failure.Family";
                case WishKind.Fortune: return "Arcana.Genie.Wish.Failure.Fortune";
                case WishKind.Beauty: return "Arcana.Genie.Wish.Failure.Beauty";
                case WishKind.FreeGenie: return "Arcana.Genie.Wish.Failure.Freedom";
                case WishKind.Youth: return "Arcana.Genie.Wish.Failure.Youth";
                case WishKind.Fame: return scandal ? "Arcana.Genie.Wish.Failure.Scandal" : "Arcana.Genie.Wish.Failure.Fame";
                default: return null;
            }
        }

        internal static bool CanReceive(bool dead, bool playableGhost, bool beingReaped)
        { return (!dead || playableGhost) && !beingReaped; }

        internal static bool CanOffer(WishDefinition wish, bool installed, bool lamp)
        { return wish != null && installed && (!wish.LampOnly || lamp); }

        internal static float NormalizedPerformance(float performance, bool xpBased)
        { return xpBased ? performance * 100f : performance; }

        internal static bool CanGainFame(uint level, bool installed, bool enabled)
        { return installed && enabled && level < 4; }
    }
}
