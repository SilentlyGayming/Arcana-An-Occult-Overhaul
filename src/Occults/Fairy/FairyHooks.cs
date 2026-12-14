namespace Arcana
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.CAS;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Pools;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.SimIFace;

    internal static class FairyHooks
    {
        // Hide the obsolete reward through its age mask while preserving its ID and price.
        internal static void HideObsoleteFairyReward()
        {
            if (!GameUtils.IsInstalled(ProductVersion.EP7)) return;
            try
            {
                // GetTraitFromDictionary returns a clone, not the template used by the shop.
                // GetDictionaryTraits enumerates the actual dictionary values.
                Sims3.Gameplay.ActorSystems.Trait trait = null;
                foreach (Sims3.Gameplay.ActorSystems.Trait candidate in TraitManager.GetDictionaryTraits)
                {
                    if (candidate.Guid == TraitNames.FairyQueen) { trait = candidate; break; }
                }
                if (trait == null) throw new InvalidOperationException("FairyQueen trait template was not found.");
                FieldInfo dataField = typeof(Sims3.Gameplay.ActorSystems.Trait).GetField("mNonPersistableData", BindingFlags.Instance | BindingFlags.NonPublic);
                if (dataField == null) throw new MissingFieldException("Trait", "mNonPersistableData");
                object data = dataField.GetValue(trait);
                FieldInfo ageField = data.GetType().GetField("mAgeSpeciesAvailabiltiyFlag", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
                if (ageField == null) throw new MissingFieldException("Trait.NonPersistableData", "mAgeSpeciesAvailabiltiyFlag");
                ageField.SetValue(data, Sims3.SimIFace.CAS.CASAGSAvailabilityFlags.GenderMask);
                dataField.SetValue(trait, data);
                if (trait.AgeSpeciesAvailabiltiyFlag != Sims3.SimIFace.CAS.CASAGSAvailabilityFlags.GenderMask ||
                    trait.TraitValidForAgeSpecies(Sims3.SimIFace.CAS.CASAGSAvailabilityFlags.HumanYoungAdult))
                    throw new InvalidOperationException("FairyQueen template still admits a human Sim to the reward shop.");
            }
            catch (ResetException) { throw; }
            catch (Exception error) { JournalBootstrap.ReportOnce("Hiding obsolete Fairy lifetime reward", error); }
        }
    }

    // Only inactive-household Fairies may choose tricks autonomously, and only against Sims they
    // already dislike.
    internal static class FairyTrickAutonomy
    {
        internal static bool Allows(Sim actor, FairyAbility ability, Sim target, bool autonomous)
        {
            if (!autonomous || ability == null || (ability.Tags & CostTags.Trick) == 0) return true;
            if (actor == null || target == null || actor == target || actor.SimDescription == null
                || target.SimDescription == null || actor.HasBeenDestroyed || target.HasBeenDestroyed) return false;
            Household active = Household.ActiveHousehold;
            if (actor.IsSelectable || (active != null && actor.Household == active)) return false;
            Sims3.Gameplay.Socializing.Relationship relation = Sims3.Gameplay.Socializing.Relationship.Get(actor, target, false);
            return relation != null && relation.LTR != null && relation.LTR.Liking < 0f;
        }
    }

    internal static class FairyNativeBindings
    {
        private const string Fairy = "Sims3.Gameplay.ActorSystems.OccultFairy+";
        private const string Aura = Fairy + "ProjectAura+Definition";
        private const string Stop = Fairy + "StopAura+Definition";
        private const string Trick = Fairy + "FairySocialPlayTrick+Definition";
        private const string Flight = "Sims3.Gameplay.Actors.Sim+ICanFly+Definition";
        private const string Repair = "Sims3.Gameplay.ObjectComponents.RepairableComponent+FairyRepair+Definition";
        private const string Bloom = "Sims3.Gameplay.Objects.Gardening.Plant+Bloom+Definition";
        private const string Trap = "Sims3.Gameplay.ObjectComponents.FairySetBoobyTrap+Definition";
        private const string Social = "Sims3.Gameplay.Socializing.SocialInteractionA+Definition";
        private const string BestowGift = Fairy + "BestowFairyGift+Definition";
        private const System.Reflection.BindingFlags Fields = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
        private static readonly Dictionary<string, System.Reflection.FieldInfo> fields = new Dictionary<string, System.Reflection.FieldInfo>();

        internal static bool NativeType(InteractionDefinition native)
        {
            return native != null && (native.GetType().Assembly == typeof(Sim).Assembly
                || native.GetType().Assembly == typeof(Sims3.Gameplay.Objects.Miscellaneous.FairyHouse).Assembly);
        }
        private static string Name(InteractionDefinition native)
        {
            return NativeType(native) ? native.GetType().FullName : String.Empty;
        }
        private static System.Reflection.FieldInfo Field(Type type, string name)
        {
            if (type == null) return null;
            string key = type.FullName + ":" + name;
            System.Reflection.FieldInfo field;
            if (!fields.TryGetValue(key, out field)) { field = type.GetField(name, Fields); fields[key] = field; }
            return field;
        }
        internal static void Clear() { fields.Clear(); }

        internal static bool SuccessfulTrick(InteractionInstance running)
        {
            if (running == null || running.Cancelled) return false;
            if (running is OccultFairy.FairySocialPlayTrick)
            {
                System.Reflection.FieldInfo field = Field(typeof(OccultFairy.FairySocialPlayTrick), "mSuccessfulTrick");
                return field != null && field.GetValue(running) is bool && (bool)field.GetValue(running);
            }
            Sims3.Gameplay.Socializing.SocialInteractionA social = running as Sims3.Gameplay.Socializing.SocialInteractionA;
            return social != null && social.TargetEffect != null && social.WasSocialAccepted();
        }
        internal static bool IsPairedSocial(InteractionDefinition native)
        {
            string name = Name(native);
            return name == Trick || name == BestowGift || (name == Social && For(native, null) != null);
        }
        internal static bool IsAuraStop(InteractionDefinition native) { return Name(native) == Stop; }
        internal static bool IsWing(InteractionDefinition native)
        {
            string name = Name(native);
            return name == Fairy + "PickNewWings+Definition" || name == Fairy + "SetWingColor+Definition";
        }
        internal static bool IsTrap(InteractionDefinition native) { return Name(native) == Trap; }
        internal static bool IsKnownFamily(InteractionDefinition native)
        {
            string name = Name(native);
            return name == Aura || name == Stop || name == Trick || name == Flight || name == Repair || name == Bloom || name == Trap || name == BestowGift || IsWing(native);
        }
        internal static FairyAbility For(InteractionDefinition native, IGameObject target)
        {
            string id = null;
            string name = Name(native);
            switch (name)
            {
                case Flight: id = "flight_of_felicity"; break;
                case Repair: id = "fairy_repair"; break;
                case Bloom: id = "bloom"; break;
                case Aura:
                    System.Reflection.FieldInfo buffField = Field(native.GetType(), "mBuff");
                    if (buffField == null) break;
                    switch ((BuffNames)buffField.GetValue(native))
                    {
                        case BuffNames.FairyAuraProjectingSoothe: id = "aura_soothing"; break;
                        case BuffNames.FairyAuraProjectingCreative: id = "aura_creativity"; break;
                        case BuffNames.FairyAuraProjectingMind: id = "aura_body_mind"; break;
                    }
                    break;
                case Trick:
                    System.Reflection.FieldInfo trickField = Field(native.GetType(), "mFairyTrickType");
                    if (trickField == null) break;
                    switch (trickField.GetValue(native).ToString())
                    {
                        case "HotHead": id = "hot_head"; break;
                        case "ChatteringTeeth": id = "chattering_teeth"; break;
                        case "TummyTwister": id = "tummy_twister"; break;
                        case "Skivvies": id = "skivvies"; break;
                    }
                    break;
                case Social:
                case BestowGift:
                    switch (FairyMenu.ActionKey(native))
                    {
                        case "Fairy Bestow Flight of Felicity": id = "flight_of_felicity"; break;
                        case "Fairy Bestow Golden Toad": id = "gold_and_toads"; break;
                        case "Fairy Bestow Inner Beauty": id = "inner_beauty"; break;
                    }
                    break;
                case Trap:
                    if (!(target is IFairyBoobyTrap)) break;
                    if (target is Sims3.Gameplay.Objects.Plumbing.Toilet) id = "toilet_trap";
                    else if (target is Sims3.Gameplay.Objects.Plumbing.Shower || target is Sims3.Gameplay.Objects.Plumbing.ShowerTub) id = "shower_trap";
                    else if (target is Sims3.Gameplay.Objects.Miscellaneous.TrashcanOutside) id = "trash_can_trap";
                    else if (target is Sims3.Gameplay.Objects.Seating.MultiSeatObject) id = "sofa_trap";
                    else if (target is Sims3.Gameplay.Core.Mailbox) id = "mailbox_trap";
                    else if (target is Sims3.Gameplay.Objects.Miscellaneous.AncientPortal) id = "llama_trap";
                    break;
            }
            return id == null ? null : FairyAbilityCatalog.Find(id);
        }

        // Temporarily replace only verified native skill thresholds, then restore them after the
        // synchronous test.
        internal static InteractionDefinition TestDefinition(InteractionDefinition native, FairyAbility ability)
        {
            if (ability == null || Name(native) != Aura) return native;
            System.Reflection.FieldInfo field = Field(native.GetType(), "mLevelRequired");
            if (field == null) return native;
            InteractionDefinition copy = (InteractionDefinition)NativeSpellCosts.CloneMethod.Invoke(native, null);
            field.SetValue(copy, 0);
            return copy;
        }
        internal static IDisposable TestScope(InteractionDefinition native, FairyAbility ability)
        {
            if (ability == null || native == null) return new ThresholdScope(null);
            Type owner = native.GetType().DeclaringType;
            string name = Name(native);
            string field = null;
            switch (name)
            {
                case Flight: field = "kMinICanFlyFairyLevel"; break;
                case Repair: field = "kRequiredFairySkillLevel"; break;
                case Bloom: field = "kMinLevelForBloom"; break;
                case Trick: field = "kTrickAvailableLevel"; break;
                case Social:
                case BestowGift:
                    owner = typeof(OccultFairy).GetNestedType("FairySocialPlayTrick", System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic);
                    switch (ability.Id)
                    {
                        case "flight_of_felicity": field = "kRequiredleLevelForFlightOfFelicity"; break;
                        case "gold_and_toads": field = "kRequiredleLevelForGoldenToad"; break;
                        case "inner_beauty": field = "kRequiredleLevelForInnerBeauty"; break;
                    }
                    break;
            }
            return new ThresholdScope(field == null ? null : Field(owner, field));
        }
        private sealed class ThresholdScope : IDisposable
        {
            private readonly System.Reflection.FieldInfo field;
            private readonly object original, replacement;
            internal ThresholdScope(System.Reflection.FieldInfo field)
            {
                if (field == null || !field.IsStatic || field.IsInitOnly || field.IsLiteral) return;
                object value = field.GetValue(null);
                if (value is int) replacement = 0;
                else if (value is int[]) replacement = new int[((int[])value).Length];
                else return;
                this.field = field; original = value;
                field.SetValue(null, replacement);
            }
            public void Dispose() { if (field != null && object.Equals(field.GetValue(null), replacement)) field.SetValue(null, original); }
        }
    }

    // Temporarily swap the native buff template for an additional aura and restore it before
    // publishing the instance.
    internal sealed class FairyAuraAddition : IDisposable
    {
        private static readonly System.Reflection.FieldInfo Info = typeof(Buff).GetField("mInfo", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
        [Persistable(false)] private static readonly Dictionary<ulong, Slot> Slots = new Dictionary<ulong, Slot>();
        private readonly ulong key;
        private readonly Slot slot;
        private readonly Sim actor;
        private bool disposed;

        private sealed class Slot
        {
            internal BuffInstance Original, Temporary;
            internal readonly List<Sim> Actors = new List<Sim>();
        }

        private sealed class Projecting : BuffFairyAuraProjecting
        {
            private readonly Slot slot;
            internal Projecting(Buff.BuffData data, Slot owner) : base(data) { slot = owner; }
            public override void OnAddition(BuffManager manager, BuffInstance instance, bool travelReaddition)
            {
                instance.mBuff = slot.Original.mBuff;
                BuffFairyAuraProjecting.BuffAuraInstanceBase aura = instance as BuffFairyAuraProjecting.BuffAuraInstanceBase;
                if (aura != null && !travelReaddition && slot.Actors.Contains(manager.Actor))
                    aura.OnAddition(manager.Actor); // EA's exact per-aura effects, without outer single-aura eviction.
                else slot.Original.mBuff.OnAddition(manager, instance, travelReaddition);
            }
        }

        private FairyAuraAddition(ulong key, Slot slot, Sim actor)
        { this.key = key; this.slot = slot; this.actor = actor; }

        internal static FairyAuraAddition Open(Sim actor, FairyAbility ability)
        {
            ulong key = (ulong)FairyAuras.ProjectingBuff(ability);
            BuffInstance template;
            if (Info == null || !BuffManager.BuffDictionary.TryGetValue(key, out template) || template == null) return null;
            Slot slot;
            if (Slots.TryGetValue(key, out slot))
            {
                if (!Object.ReferenceEquals(template, slot.Temporary)) return null;
            }
            else
            {
                // Never overwrite a foreign replacement. Use the native data and
                // native Clone contract, not a re-created/tuned approximation.
                if (template.mBuff == null || template.mBuff.GetType() != typeof(BuffFairyAuraProjecting)) return null;
                Buff.BuffData data = Info.GetValue(template.mBuff) as Buff.BuffData;
                if (data == null || !(template is BuffFairyAuraProjecting.BuffAuraInstanceBase)) return null;
                slot = new Slot();
                slot.Original = template;
                slot.Temporary = template.Clone();
                slot.Temporary.mBuff = new Projecting(data, slot);
                Slots.Add(key, slot);
                BuffManager.BuffDictionary[key] = slot.Temporary;
            }
            slot.Actors.Add(actor);
            return new FairyAuraAddition(key, slot, actor);
        }

        private static void Restore(ulong key, Slot slot)
        {
            BuffInstance current;
            if (BuffManager.BuffDictionary.TryGetValue(key, out current) && Object.ReferenceEquals(current, slot.Temporary))
                BuffManager.BuffDictionary[key] = slot.Original;
            slot.Actors.Clear();
        }

        internal static void Clear()
        {
            foreach (KeyValuePair<ulong, Slot> pair in Slots) Restore(pair.Key, pair.Value);
            Slots.Clear();
        }

        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            slot.Actors.Remove(actor);
            Slot current;
            if (slot.Actors.Count != 0 || !Slots.TryGetValue(key, out current) || !Object.ReferenceEquals(current, slot)) return;
            Restore(key, slot);
            Slots.Remove(key);
        }
    }

    internal static class FairyTuning
    {
        private static readonly Dictionary<InteractionTuning, InteractionTuning> opened = new Dictionary<InteractionTuning, InteractionTuning>();

        internal static InteractionTuning Open(InteractionTuning tuning)
        {
            if (tuning == null || tuning.Availability == null || tuning.Availability.SkillThresholdType != SkillNames.FairyMagic) return tuning;
            if (opened.ContainsValue(tuning)) return tuning;
            InteractionTuning copy;
            if (opened.TryGetValue(tuning, out copy)) return copy;
            copy = (InteractionTuning)NativeSpellCosts.CloneMethod.Invoke(tuning, null);
            Availability availability = (Availability)NativeSpellCosts.CloneMethod.Invoke(tuning.Availability, null);
            availability.SkillThresholdType = SkillNames.None;
            copy.Availability = availability;
            opened.Add(tuning, copy);
            return copy;
        }

        private static readonly Dictionary<InteractionTuning, InteractionTuning> openedWings = new Dictionary<InteractionTuning, InteractionTuning>();

        // Remove only FairyQueen from a private tuning copy; keep the native picker and its other
        // restrictions.
        internal static InteractionTuning OpenWings(InteractionTuning tuning)
        {
            if (tuning == null || tuning.Availability == null || tuning.Availability.RequiredTraits == null
                || !tuning.Availability.RequiredTraits.Contains(TraitNames.FairyQueen)) return tuning;
            InteractionTuning copy;
            if (openedWings.TryGetValue(tuning, out copy)) return copy;
            copy = (InteractionTuning)NativeSpellCosts.CloneMethod.Invoke(tuning, null);
            Availability availability = (Availability)NativeSpellCosts.CloneMethod.Invoke(tuning.Availability, null);
            List<TraitNames> requiredTraits = new List<TraitNames>(availability.RequiredTraits);
            requiredTraits.RemoveAll(delegate(TraitNames trait) { return trait == TraitNames.FairyQueen; });
            availability.RequiredTraits = requiredTraits.Count == 0 ? null : requiredTraits;
            copy.Availability = availability;
            openedWings.Add(tuning, copy);
            return copy;
        }

        internal static void Clear() { opened.Clear(); openedWings.Clear(); }
    }

    // EA's color definition requires FairyQueen (King/Queen of the Fae).
    // Replace only that eligibility test; keep EA's selected-color field,
    // CreateInstance implementation, native immediate interaction and wing data.
    [Persistable, DoesntRequireTuning]
    internal sealed class RankedFairyWingColorDefinition : OccultFairy.SetWingColor.Definition
    {
        internal RankedFairyWingColorDefinition(OccultFairy.SetWingColor.Definition original)
        {
            MenuText = original.MenuText;
            MenuPath = original.MenuPath;
            TargetColor = original.TargetColor;
        }
        protected override bool Test(Sim actor, Sim target, bool isAutonomous, ref GreyedOutTooltipCallback tooltip)
        {
            return actor != null && actor == target && !isAutonomous && !(actor.Posture is SwimmingInPool)
                && FairyMenuDefinition.WingRankAllowed(actor);
        }
    }
}
