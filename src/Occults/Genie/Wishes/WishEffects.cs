namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::Sims3.Gameplay;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.CelebritySystem;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.EventSystem;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects;
    using global::Sims3.Gameplay.Objects.HobbiesSkills;
    using global::Sims3.Gameplay.Opportunities;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI;
    using global::Sims3.UI.Hud;

    internal sealed class WishSelection
    {
        internal Sim Lover;
        internal Urnstone Grave;
    }

    internal static class WishEffects
    {
        internal static bool CanReceive(Sim target)
        {
            if (target == null || target.HasBeenDestroyed || target.SimDescription == null || !target.SimDescription.IsHuman ||
                target.BuffManager == null || target.TraitManager == null) return false;
            InteractionInstance current = target.CurrentInteraction;
            bool reaping = target.DeathReactionBroadcast != null || current is Urnstone.KillSim || current != null && current.InteractionDefinition is SocialInteractionB.DefinitionDeathInteraction;
            return WishRules.CanReceive(target.SimDescription.IsDead, (target.SimDescription.IsPlayableGhost || target.SimDescription.IsGhost && target.IsSelectable), reaping);
        }

        internal static bool Eligible(Sim genie, Sim target, WishKind kind, WishMode mode)
        {
            if (!CanReceive(target)) return false;
            WishDefinition definition = WishCatalog.Find(kind);
            if (definition == null || !WishRules.CanOffer(definition, GameUtils.IsInstalled(definition.Product), mode == WishMode.Lamp)) return false;
            SimDescription sim = target.SimDescription;
            switch (kind)
            {
                case WishKind.WorldPeace:
                    WishRecord world = WishState.Read(sim, false);
                    return (world == null || world.WorldEnds == 0) &&
                        !target.HasTrait(target.HasTrait(TraitNames.Evil) ? TraitNames.WishedWorldMisery : TraitNames.WishedWorldPeace);
                case WishKind.Resurrect: return Graves(target).Count > 0;
                case WishKind.MoreWishes: return WishLamp.Lamp(genie) != null;
                case WishKind.Love: return Lovers(target).Count > 0 && (!sim.IsEP11Bot || target.HasTrait(TraitNames.CapacityToLoveChip));
                case WishKind.LongLife: return !sim.IsEP11Bot && !sim.IsFrankenstein && !target.HasTrait(TraitNames.WishedForLongLife) && sim.AgingState != null;
                case WishKind.LargeFamily: return !sim.IsMummy && !target.IsSimBot && !sim.IsEP11Bot &&
                    !target.HasTrait(TraitNames.WishedForLargeFamily);
                case WishKind.Happiness:
                    WishRecord joy = WishState.Read(sim, false);
                    return (joy == null || joy.JoyEnds == 0) && !target.BuffManager.HasElement(WishBuffs.ConcealedHappiness) &&
                        !target.HasTrait(TraitNames.WishedForHappiness) && !target.BuffManager.HasElement(WishBuffs.BorrowedJoy) && (!sim.IsEP11Bot || target.HasTrait(TraitNames.HumanEmotionChip));
                case WishKind.Fortune: return sim.Household != null;
                case WishKind.Beauty: return sim.TeenOrAbove && !target.HasTrait(TraitNames.WishedForBeauty) && !WishBuffs.HasBeautyPenalty(target);
                case WishKind.FreeGenie: return WishLamp.CanFree(genie, target);
                case WishKind.CheatDeath:
                    WishRecord protection = WishState.Read(sim, false);
                    return !sim.IsDead && sim.TeenOrAbove && !sim.IsEP11Bot && (protection == null || !protection.CheatDeath && !protection.CheatDeathAttempted);
                case WishKind.Youth: return CanUseYouth(target);
                case WishKind.Fame: return sim.TeenOrAbove && target.CelebrityManager != null && WishRules.CanGainFame(target.CelebrityManager.Level,
                    GameUtils.IsInstalled(ProductVersion.EP3), sim.CanBeCelebrity);
            }
            return false;
        }

        private static bool CanUseYouth(Sim target)
        {
            if (!WishAgeDown.CanRun || !GameUtils.IsInstalled(ProductVersion.EP4) || !target.SimDescription.Adult && !target.SimDescription.Elder) return false;
            GreyedOutTooltipCallback tooltip = null;
            return target.SimDescription.AgingState != null && new YoungAgainPotion { IsMixedDrink = true }.UsePotionTest(target, ref tooltip);
        }

        private static bool Romantic(Sim wisher, Sim other)
        {
            if (other == null || other == wisher || other.HasBeenDestroyed || other.SimDescription == null || !CanReceive(other) ||
                !wisher.SimDescription.TeenOrAbove || !other.SimDescription.TeenOrAbove || wisher.SimDescription.Teen != other.SimDescription.Teen ||
                GenieAbilities.IsGenie(other) || (other.OccultManager != null && other.OccultManager.HasOccultType(OccultTypes.TimeTraveler)) ||
                other.SimDescription.IsEP11Bot != wisher.SimDescription.IsEP11Bot) return false;
            if (wisher.Genealogy == null || other.Genealogy == null || wisher.Genealogy.IsSufficientlyRelatedToRuleOutRomance(other.Genealogy)) return false;
            return OccultImaginaryFriend.CanSimGetRomanticWithSim(wisher, other) && wisher.CanGetRomantic(other, false) &&
                WishConsequences.CanStartLove(wisher, other);
        }

        internal static List<Sim> Lovers(Sim target)
        {
            List<Sim> result = new List<Sim>();
            if (target.SocialComponent != null)
                foreach (Sim other in target.SocialComponent.GetRelationshipsWithLikingAbove(WishRules.RomanceMinLiking)) if (Romantic(target, other)) result.Add(other);
            return result;
        }

        internal static List<Urnstone> Graves(Sim wisher)
        {
            List<Urnstone> result = new List<Urnstone>();
            foreach (Urnstone grave in Sims3.Gameplay.Queries.GetObjects<Urnstone>())
                if (CanUseGrave(grave) && (grave.LotCurrent == LotManager.ActiveLot || grave.LotCurrent == wisher.LotCurrent ||
                    wisher.Inventory != null && wisher.Inventory.Contains(grave) ||
                    wisher.Household != null && grave.LotCurrent == wisher.LotHome))
                    result.Add(grave);
            if (wisher.SocialComponent != null)
            {
                foreach (Sim known in wisher.SocialComponent.GetRelationshipsWithLikingAbove(WishRules.RomanceMinLiking))
                {
                    if (known == null || known.SimDescription == null || !known.SimDescription.IsPlayableGhost) continue;
                    Urnstone grave = Urnstone.FindGhostsGrave(known);
                    if (CanUseGrave(grave) && !result.Contains(grave)) result.Add(grave);
                }
            }
            return result;
        }

        private static bool CanUseGrave(Urnstone grave)
        {
            if (grave == null || grave.HasBeenDestroyed || grave.InUse) return false;
            SimDescription dead = grave.DeadSimsDescription;
            if (dead == null || !dead.IsGhost || !dead.IsDead) return false;
            Sim ghost = dead.CreatedSim;
            return ghost == null || ghost.DeathReactionBroadcast == null && !(ghost.CurrentInteraction is Urnstone.KillSim) &&
                (ghost.CurrentInteraction == null || !(ghost.CurrentInteraction.InteractionDefinition is SocialInteractionB.DefinitionDeathInteraction));
        }

        internal static WishSelection Select(Sim wisher, WishKind kind)
        {
            WishSelection result = new WishSelection();
            if (kind == WishKind.Love) result.Lover = Pick(Lovers(wisher), kind) as Sim;
            if (kind == WishKind.Resurrect) result.Grave = Pick(Graves(wisher), kind) as Urnstone;
            return kind == WishKind.Love && result.Lover == null || kind == WishKind.Resurrect && result.Grave == null ? null : result;
        }

        private static object Pick<T>(List<T> choices, WishKind kind) where T : class
        {
            List<ObjectPicker.RowInfo> rows = new List<ObjectPicker.RowInfo>();
            foreach (T choice in choices)
            {
                Sim sim = choice as Sim;
                Urnstone grave = choice as Urnstone;
                SimDescription desc = sim != null ? sim.SimDescription : grave.DeadSimsDescription;
                rows.Add(new ObjectPicker.RowInfo(choice, new List<ObjectPicker.ColumnInfo> {
                    new ObjectPicker.ThumbAndTextColumn(desc.GetThumbnailKey(ThumbnailSize.Large, 0), desc.FullName) }));
            }
            string tabIcon = kind == WishKind.Resurrect ? "DeadSimImage" : "RelationshipSimImage";
            List<ObjectPicker.RowInfo> selected = ObjectPickerDialog.Show(true, ModalDialog.PauseMode.PauseSimulator,
                GenieWishDialog.DisplayName(WishCatalog.Find(kind), false, false), Localization.LocalizeString("Ui/Caption/ObjectPicker:OK"),
                Localization.LocalizeString("Ui/Caption/ObjectPicker:Cancel"),
                new List<ObjectPicker.TabInfo> { new ObjectPicker.TabInfo(tabIcon, Localization.LocalizeString("Ui/Tooltip/CAS/LoadSim:Header"), rows) },
                new List<ObjectPicker.HeaderInfo> { new ObjectPicker.HeaderInfo("Ui/Caption/ObjectPicker:Name", "Ui/Tooltip/ObjectPicker:Name", 500) }, 1);
            return selected == null || selected.Count == 0 ? null : selected[0].Item;
        }

        internal static bool ValidateSelection(Sim wisher, WishKind kind, WishSelection selection)
        {
            return selection != null && (kind != WishKind.Love || Lovers(wisher).Contains(selection.Lover)) &&
                (kind != WishKind.Resurrect || Graves(wisher).Contains(selection.Grave));
        }

        internal static bool Apply(Sim genie, Sim wisher, WishKind kind, bool success, WishSelection selected, WishCommit commit)
        {
            if (!success) return Fail(genie, wisher, kind, selected, commit);
            SimDescription sim = wisher.SimDescription;
            switch (kind)
            {
                case WishKind.WorldPeace:
                    return WishConsequences.World(wisher, true, commit);
                case WishKind.Resurrect:
                    return ResolveGhost(wisher, selected.Grave, true, commit);
                case WishKind.MoreWishes:
                    commit.EffectApplied();
                    EventTracker.SendEvent(EventTypeId.kWishForMoreWishes, wisher);
                    return true;
                case WishKind.Love:
                    return Romantic(wisher, selected.Lover) && WishConsequences.Love(wisher, selected.Lover, true, commit);
                case WishKind.LongLife:
                    if (!GrantTrait(wisher, TraitNames.WishedForLongLife, commit)) return false;
                    EventTracker.SendEvent(EventTypeId.kWishForLongLife, wisher);
                    return true;
                case WishKind.LargeFamily:
                    if (!GrantTrait(wisher, TraitNames.WishedForLargeFamily, commit)) return false;
                    wisher.BuffManager.AddElement(BuffNames.WishForLargeFamily, Origin.FromGenie);
                    EventTracker.SendEvent(EventTypeId.kWishForLargeFamily, wisher);
                    return true;
                case WishKind.Happiness:
                    if (!GrantTrait(wisher, TraitNames.WishedForHappiness, commit)) return false;
                    wisher.BuffManager.AddElement(BuffNames.WishHappiness, Origin.FromGenie);
                    EventTracker.SendEvent(EventTypeId.kWishForHappiness, wisher);
                    return true;
                case WishKind.Fortune:
                    Household household = wisher.Household;
                    if (household == null) return false;
                    int oldFunds = household.FamilyFunds;
                    try { household.ModifyFamilyFunds(WishRules.Fortune); }
                    finally { if (household.FamilyFunds != oldFunds) commit.EffectApplied(); }
                    if (!commit.Applied) return false;
                    EventTracker.SendEvent(EventTypeId.kWishForFortune, wisher);
                    return true;
                case WishKind.Beauty:
                    if (!GrantTrait(wisher, TraitNames.WishedForBeauty, commit)) return false;
                    EventTracker.SendEvent(EventTypeId.kWishForBeauty, wisher);
                    return true;
                case WishKind.FreeGenie:
                    if (!wisher.OpportunityManager.AddOpportunityNow(OpportunityNames.EP6_ReleaseGenie_FreezeLamp, true, false)) return false;
                    commit.EffectApplied();
                    return true;
                case WishKind.CheatDeath:
                    WishRecord protection = WishState.Read(sim, true);
                    if (protection == null) return false;
                    protection.CheatDeath = true;
                    protection.CheatDeathAttempted = true;
                    commit.EffectApplied();
                    return true;
                case WishKind.Youth:
                    return false;
                case WishKind.Fame:
                    uint level = wisher.CelebrityManager.Level;
                    try { wisher.CelebrityManager.ForceSetLevel(level + 1); }
                    finally { if (wisher.CelebrityManager.Level != level) commit.EffectApplied(); }
                    return commit.Applied;
                default:
                    return false;
            }
        }

        private static bool GrantTrait(Sim wisher, TraitNames trait, WishCommit commit)
        {
            try { wisher.TraitManager.AddHiddenElement(trait); }
            finally { if (wisher.HasTrait(trait)) commit.EffectApplied(); }
            return commit.Applied;
        }

        private static bool Fail(Sim genie, Sim wisher, WishKind kind, WishSelection selected, WishCommit commit)
        {
            SimDescription sim = wisher.SimDescription;
            float hours = 24f;
            string moodlet;
            switch (kind)
            {
                case WishKind.WorldPeace:
                    return WishConsequences.World(wisher, false, commit);
                case WishKind.Resurrect:
                    if (!ResolveGhost(wisher, selected.Grave, false, commit)) return false;
                    moodlet = "UnfinishedBusiness";
                    break;
                case WishKind.MoreWishes:
                    commit.EffectApplied();
                    moodlet = "EmptyLamp";
                    break;
                case WishKind.Love:
                    return Romantic(wisher, selected.Lover) && WishConsequences.Love(wisher, selected.Lover, false, commit);
                case WishKind.LongLife:
                    if (!WishAging.LoseDays(wisher, 2f, false)) return false;
                    commit.EffectApplied();
                    moodlet = "BorrowedTime";
                    break;
                case WishKind.LargeFamily:
                    if (!GenieOutcomeBuffs.TryGive(wisher, "EmptyNest", 48f)) return false;
                    commit.EffectApplied();
                    return true;
                case WishKind.Happiness:
                    WishRecord joy = WishState.Read(sim, true);
                    if (joy == null) return false;
                    joy.JoyEnds = WishState.After(24f);
                    joy.SadEnds = WishState.After(48f);
                    joy.ConcealedJoy = true;
                    commit.EffectApplied();
                    WishBuffs.ShowConcealedJoy(wisher);
                    return true;
                case WishKind.Fortune:
                    if (!WishRepossession.Request(wisher)) return false;
                    commit.EffectApplied();
                    moodlet = "RepossessedWish";
                    break;
                case WishKind.Beauty:
                    GenieOutcomeBuffs.Give(wisher, "BeautyTurned", 48f);
                    commit.EffectApplied();
                    return true;
                case WishKind.FreeGenie:
                    if (!WishLamp.Escape(genie, wisher, commit)) return false;
                    moodlet = "GenieEscaped";
                    break;
                case WishKind.CheatDeath:
                    WishRecord protection = WishState.Read(sim, true);
                    if (protection == null) return false;
                    protection.CheatDeathAttempted = true;
                    commit.EffectApplied();
                    return true;
                case WishKind.Youth:
                    if (!WishAging.LoseDays(wisher, 5f, true)) return false;
                    commit.EffectApplied();
                    moodlet = "FleetingYouth";
                    hours = 48f;
                    break;
                case WishKind.Fame:
                    if (wisher.CelebrityManager.Level > 0)
                    {
                        if (!WishConsequences.Accuse(wisher)) return false;
                        commit.EffectApplied();
                        return true;
                    }
                    moodlet = "BadName";
                    break;
                default:
                    return false;
            }
            GenieOutcomeBuffs.Give(wisher, moodlet, hours);
            commit.EffectApplied();
            return true;
        }

        private static bool ResolveGhost(Sim wisher, Urnstone grave, bool resurrect, WishCommit commit)
        {
            if (!CanUseGrave(grave)) return false;
            SimDescription dead = grave.DeadSimsDescription;
            Sim original = dead.CreatedSim;
            try
            {
                if (!SpawnGhost(wisher, grave)) return false;
                Sim ghost = dead.CreatedSim;
                if (ghost == null || ghost.HasBeenDestroyed) return false;
                if (resurrect)
                {
                    grave.GhostToSim(ghost, true, !dead.IsPlayableGhost);
                    if (dead.IsDead) return false;
                    commit.EffectApplied();
                    ghost.UpdateWalkStyle();
                    EventTracker.SendEvent(EventTypeId.kResurrectedSim, wisher, ghost);
                }
                else commit.EffectApplied();
                return true;
            }
            finally
            {
                if (resurrect ? !dead.IsDead : original == null && dead.CreatedSim != null && !dead.CreatedSim.HasBeenDestroyed)
                    commit.EffectApplied();
            }
        }

        private static bool SpawnGhost(Sim wisher, Urnstone grave)
        {
            if (grave == null || grave.HasBeenDestroyed || grave.DeadSimsDescription == null) return false;
            Sim ghost = grave.DeadSimsDescription.CreatedSim;
            if (ghost == null) return grave.GhostSpawn(false, wisher.Position, wisher.LotCurrent, false, 5f);
            if ((ghost.Position - wisher.Position).Length() <= 4f && ghost.LotCurrent == wisher.LotCurrent) return true;
            return GlobalFunctions.PlaceAtGoodLocation(ghost, new World.FindGoodLocationParams(wisher.Position), false)
                && ghost.LotCurrent == wisher.LotCurrent;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Careers;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.SimIFace;
    using global::Sims3.SimIFace.CAS;

    [Persistable]
    public sealed class WishEffectSkill : Skill
    {
        internal const SkillNames WishGuid = (SkillNames)0xA9C4B6E3;
        private const int StreamVersion = 5;
        private WishRecord record = new WishRecord();
        private bool restoreTravelBuffs;
        private float wrongMinutes, beautyMinutes, loveMinutes, joyMinutes;
        private int wrongMood;
        private ulong loveTargetId;

        internal void RestoreTravelBuffs(Sims3.Gameplay.Actors.Sim sim)
        {
            if (!restoreTravelBuffs) return;
            WishBuffs.RestoreTravel(sim, wrongMinutes, wrongMood, beautyMinutes, loveMinutes, loveTargetId, joyMinutes);
            restoreTravelBuffs = false;
        }

        internal WishRecord Record { get { if (record == null) record = new WishRecord(); return record; } }
        public WishEffectSkill() : this(WishGuid) { }
        public WishEffectSkill(SkillNames guid) : base(guid) { }
        internal static WishEffectSkill Prototype()
        {
            WishEffectSkill skill = new WishEffectSkill();
            NonPersistableSkillData data = new NonPersistableSkillData();
            data.Name = "Arcana.Genie.WishRecord"; data.Description = "Arcana.Genie.WishRecord";
            data.MaxSkillLevel = 1; data.PointsForNextLevel = new int[] { int.MaxValue };
            data.SkillCategory = SkillCategory.Hidden; data.SkillProductVersion = ProductVersion.EP6;
            data.AvailableAgeSpecies = CASAGSAvailabilityFlags.HumanAgeMask;
            skill.mNonPersistableData = data;
            return skill;
        }
        public override Skill Clone(SimDescription owner)
        {
            WishEffectSkill copy = (WishEffectSkill)base.Clone(owner);
            copy.record = Record.Clone(); return copy;
        }
        public override void OnSkillAddition(bool suppressTNS) { }
        public override bool OnLoadFixup() { SkillGainRate = 0f; return base.OnLoadFixup(); }
        public override bool ExportContent(IPropertyStreamWriter writer)
        {
            if (!base.ExportContent(writer)) return false;
            Sims3.Gameplay.Actors.Sim sim = SkillOwner == null ? null : SkillOwner.CreatedSim;
            if (sim != null && sim.BuffManager != null)
                WishBuffs.CaptureTravel(sim, out wrongMinutes, out wrongMood, out beautyMinutes, out loveMinutes, out loveTargetId, out joyMinutes);
            WishRecord value = Record;
            return writer.WriteBool(0xAC520001, value.CheatDeath)
                && writer.WriteInt32(0xAC520002, value.Escapes)
                && writer.WriteInt64(0xAC520003, value.JoyEnds)
                && writer.WriteInt64(0xAC520004, value.SadEnds)
                && writer.WriteBool(0xAC520005, value.CareerPending)
                && writer.WriteUint64(0xAC520006, (ulong)value.CareerGuid)
                && writer.WriteInt64(0xAC520007, value.CareerExpires)
                && writer.WriteBool(0xAC520008, value.WorkStarted)
                && writer.WriteBool(0xAC520009, value.WaitForCurrentShift)
                && writer.WriteFloat(0xAC52000A, value.PenaltyRemaining)
                && writer.WriteFloat(0xAC52000B, value.LastPerformance)
                && writer.WriteInt32(0xAC52000C, value.LastCareerLevel)
                && writer.WriteBool(0xAC52000D, value.CheatDeathAttempted)
                && writer.WriteFloat(0xAC520020, wrongMinutes)
                && writer.WriteInt32(0xAC520021, wrongMood)
                && writer.WriteFloat(0xAC520022, beautyMinutes)
                && writer.WriteFloat(0xAC520023, loveMinutes)
                && writer.WriteUint64(0xAC520024, loveTargetId)
                && writer.WriteFloat(0xAC520025, joyMinutes)
                && writer.WriteInt32(0xAC520026, StreamVersion)
                && writer.WriteInt64(0xAC520027, value.LoveRevealAt)
                && writer.WriteBool(0xAC520028, value.ConcealedJoy)
                && writer.WriteUint64(0xAC520029, value.TemporaryLoveTarget)
                && writer.WriteBool(0xAC52002A, value.TemporaryLoveHadNativeFlag)
                && writer.WriteInt64(0xAC52002B, value.WorldEnds)
                && writer.WriteInt32(0xAC52002C, value.WorldKind)
                && writer.WriteBool(0xAC52002D, value.WorldOwnsTrait)
                && writer.WriteInt64(0xAC52002F, value.FateSealEnds)
                && writer.WriteUint64(0xAC520030, value.FateVictim)
                && writer.WriteBool(0xAC520031, value.YouthPending)
                && writer.WriteUint64(0xAC520032, value.YouthViewer)
                && writer.WriteUint64(0xAC520033, value.FateDeathIssuer)
                && writer.WriteInt64(0xAC520034, value.FateDeathUntil)
                && writer.WriteBool(0xAC520035, value.FateDeathVisible)
                && WriteBlessings(writer, value);
        }

        private static bool WriteBlessings(IPropertyStreamWriter writer, WishRecord value)
        {
            long[] ends = value.Blessings();
            for (uint index = 0; index < ends.Length; index++)
                if (!writer.WriteInt64(0xAC520036 + index, ends[index])) return false;
            return writer.WriteInt32(0xAC52003C, value.Desire)
                && writer.WriteUint64(0xAC52003D, value.DesireGenie)
                && writer.WriteInt64(0xAC52003E, value.DesireAsked)
                && writer.WriteBool(0xAC52003F, value.DesireOpen)
                && writer.WriteFloat(0xAC520040, value.AthleticBonus)
                && writer.WriteBool(0xAC520041, value.InLamp)
                && writer.WriteInt64(0xAC520042, value.BlessingCooldownEnds);
        }
        public override bool ImportContent(IPropertyStreamReader reader)
        {
            if (!base.ImportContent(reader)) return false;
            record = new WishRecord();
            reader.ReadBool(0xAC520001, out record.CheatDeath, false);
            reader.ReadInt32(0xAC520002, out record.Escapes, 0);
            reader.ReadInt64(0xAC520003, out record.JoyEnds, 0);
            reader.ReadInt64(0xAC520004, out record.SadEnds, 0);
            reader.ReadBool(0xAC520005, out record.CareerPending, false);
            ulong career; reader.ReadUint64(0xAC520006, out career, 0); record.CareerGuid = (OccupationNames)career;
            reader.ReadInt64(0xAC520007, out record.CareerExpires, 0);
            reader.ReadBool(0xAC520008, out record.WorkStarted, false);
            reader.ReadBool(0xAC520009, out record.WaitForCurrentShift, false);
            reader.ReadFloat(0xAC52000A, out record.PenaltyRemaining, 0f);
            reader.ReadFloat(0xAC52000B, out record.LastPerformance, 0f);
            reader.ReadInt32(0xAC52000C, out record.LastCareerLevel, 0);
            reader.ReadBool(0xAC52000D, out record.CheatDeathAttempted, record.CheatDeath);
            reader.ReadFloat(0xAC520020, out wrongMinutes, 0f);
            reader.ReadInt32(0xAC520021, out wrongMood, -25);
            reader.ReadFloat(0xAC520022, out beautyMinutes, 0f);
            reader.ReadFloat(0xAC520023, out loveMinutes, 0f);
            reader.ReadUint64(0xAC520024, out loveTargetId, 0);
            reader.ReadFloat(0xAC520025, out joyMinutes, 0f);
            int version;
            reader.ReadInt32(0xAC520026, out version, 0);
            if (version >= 1)
            {
                reader.ReadInt64(0xAC520027, out record.LoveRevealAt, 0);
                reader.ReadBool(0xAC520028, out record.ConcealedJoy, false);
            }
            if (version >= 2)
            {
                reader.ReadUint64(0xAC520029, out record.TemporaryLoveTarget, 0);
                reader.ReadBool(0xAC52002A, out record.TemporaryLoveHadNativeFlag, false);
                reader.ReadInt64(0xAC52002B, out record.WorldEnds, 0);
                reader.ReadInt32(0xAC52002C, out record.WorldKind, 0);
                reader.ReadBool(0xAC52002D, out record.WorldOwnsTrait, false);
                reader.ReadInt64(0xAC52002F, out record.FateSealEnds, 0);
                reader.ReadUint64(0xAC520030, out record.FateVictim, 0);
                reader.ReadBool(0xAC520031, out record.YouthPending, false);
                reader.ReadUint64(0xAC520032, out record.YouthViewer, 0);
            }
            if (version >= 3)
            {
                reader.ReadUint64(0xAC520033, out record.FateDeathIssuer, 0);
                reader.ReadInt64(0xAC520034, out record.FateDeathUntil, 0);
                reader.ReadBool(0xAC520035, out record.FateDeathVisible, false);
            }
            if (version >= 4)
            {
                long[] ends = record.Blessings();
                for (uint index = 0; index < ends.Length; index++) reader.ReadInt64(0xAC520036 + index, out ends[index], 0);
                reader.ReadInt32(0xAC52003C, out record.Desire, 0);
                reader.ReadUint64(0xAC52003D, out record.DesireGenie, 0);
                reader.ReadInt64(0xAC52003E, out record.DesireAsked, 0);
                reader.ReadBool(0xAC52003F, out record.DesireOpen, false);
                reader.ReadFloat(0xAC520040, out record.AthleticBonus, 0f);
                reader.ReadBool(0xAC520041, out record.InLamp, false);
            }
            if (version >= 5) reader.ReadInt64(0xAC520042, out record.BlessingCooldownEnds, 0);
            restoreTravelBuffs = wrongMinutes > 0f || loveMinutes > 0f || joyMinutes > 0f;
            record.Escapes = Math.Max(0, record.Escapes); SkillGainRate = 0f; return true;
        }
    }

    internal sealed class WishEffectRegistration : SkillManager
    {
        internal static void Register()
        {
            Skill existing;
            if (sDictionary.TryGetValue((ulong)WishEffectSkill.WishGuid, out existing))
            {
                if (!(existing is WishEffectSkill)) throw new InvalidOperationException("Arcana wish record skill ID collision.");
                return;
            }
            sDictionary.Add((ulong)WishEffectSkill.WishGuid, WishEffectSkill.Prototype());
            sSkillEnumValues.AddNewEnumValue("ArcanaWishEffects", WishEffectSkill.WishGuid);
        }
    }
}
