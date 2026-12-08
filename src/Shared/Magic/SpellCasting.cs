namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.SimIFace;

    public sealed class NativeSpellCast : InteractionGameObjectHit<Sim, GameObject>
    {
        internal InteractionInstance Running;

        protected override bool Run()
        {
            Definition definition = InteractionDefinition as Definition;
            if (definition == null || definition.Native == null) return Fail("it has no native spell");
            if (MagicCasters.NeedsHands(Actor) && !MagicCasters.EnsureHands(Actor) && !MagicWand.HasWand(Actor))
                return Fail("Magic Hands could not be placed in the caster's inventory");
            InteractionInstanceParameters parameters = GetInteractionParameters().CloneForNewInteraction(definition.Native);
            parameters.SetInteractionObjectPair(new KnowledgePair(definition.Native, Target, InteractionObjectPair.Tuning));
            Running = definition.Native.CreateInstanceFromParameters(ref parameters);
            if (Running == null) return Fail("the game did not create " + definition.Native.GetType().FullName);
            try
            {
                bool completed = Running.RunInteraction();
                if (completed) NativeSpellCosts.Charge(Actor);
                return completed;
            }
            finally
            {
                Running = null;
            }
        }

        public override ThumbnailKey GetIconKey()
        {
            return OccultActionIcons.Thumbnail(Actor);
        }

        private bool Fail(string reason)
        {
            JournalBootstrap.ReportOnce("Native spell cast", new InvalidOperationException("The cast stopped because " + reason + "."));
            return false;
        }

        public sealed class Definition : InteractionDefinition<Sim, GameObject, NativeSpellCast>, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
        {
            internal readonly InteractionDefinition Native;

            internal Definition(InteractionDefinition native)
            {
                Native = native;
            }

            public override InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
            {
                return SpellKnowledgeGates.TestNative(Native, ref parameters, ref tooltip);
            }

            protected override bool Test(Sim actor, GameObject target, bool autonomous, ref GreyedOutTooltipCallback tooltip)
            {
                return true;
            }

            public override string GetInteractionName(ref InteractionInstanceParameters parameters)
            {
                InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
                return Native.GetInteractionName(ref original);
            }

            public override string[] GetPath(bool female)
            {
                return Native.GetPath(female);
            }

            public InteractionVisualTypes GetVisualType
            {
                get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; }
            }

            public ResourceKey GetTraitIcon(Sim sim, GameObject target)
            {
                return OccultActionIcons.For(sim);
            }

            public ResourceKey GetPathIcon(Sim sim, GameObject target)
            {
                return OccultActionIcons.For(sim);
            }
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Core;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.ObjectComponents;
    using global::Sims3.Gameplay.Services;
    using global::Sims3.Gameplay.Socializing;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::System.Reflection;
    using global::System;

    internal static class InnateSpellTests
    {
        private const BuffNames PestilenceBlock = (BuffNames)0x804E0048B3B91820UL;
        private const BuffNames IceBlock = (BuffNames)0x804E0048B3B91830UL;
        private const BuffNames FireBlockA = (BuffNames)0xB82D0015B9294950UL;
        private const BuffNames FireBlockB = (BuffNames)0x04C800171BD46B80UL;
        private const BuffNames ToadBlockA = (BuffNames)0x804E0147B62F2560UL;
        private const BuffNames ToadBlockB = (BuffNames)0x04C8001714E6C330UL;
        private static readonly uint[] BusyRoles = { 140790011U, 140790015U, 209840865U, 246634757U, 230743240U };

        internal static bool Allows(TargetSpell spell, Sim actor, Sim target, ref GreyedOutTooltipCallback tooltip)
        {
            if (spell == null || actor == null || target == null || !SpellKnowledge.Knows(actor, spell.CatalogEntry)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            string id = spell.CatalogEntry.Id;
            bool selfAllowed = id == "good_luck" || id == "love" || id == "sunlight" || spell.CatalogEntry.Category == SpellCategory.Charm;
            if (!selfAllowed && actor == target) return false;
            if (!Social(actor, target)) return false;
            if (MagicCasters.AvailablePower(actor, rules) + 0.005f < rules.FinalCost(spell.BaseCost, spell.Category, 1f))
            {
                tooltip = rules.Caster == CasterKind.Genie ? GenieMenu.SilentUnavailable :
                    InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Cast.NotEnoughPower"));
                return false;
            }
            BuffManager buffs = target.BuffManager;
            switch (id)
            {
                case "pestilence":
                    return buffs == null || !buffs.HasElement(PestilenceBlock);
                case "ice_blast":
                    if (buffs != null && buffs.HasElement(IceBlock)) return false;
                    return NotPregnant(target, ref tooltip);
                case "fire_blast":
                    if (buffs != null && buffs.HasAnyElement(new BuffNames[] { FireBlockA, FireBlockB })) return false;
                    return NotPregnant(target, ref tooltip);
                case "toadification":
                    if (buffs != null && (buffs.HasElement(ToadBlockA) || buffs.HasElement(ToadBlockB))) return false;
                    if ((target.OccultManager != null && target.OccultManager.HasAnyOccultType()) || target.SimDescription.IsGhost) return false;
                    return !(target.Service is GrimReaper);
                default:
                    return true;
            }
        }

        private static bool NotPregnant(Sim target, ref GreyedOutTooltipCallback tooltip)
        {
            if (!target.SimDescription.IsPregnant) return true;
            string text = Localization.LocalizeString(target.IsFemale, "Gameplay/Actors/Sim:PregnantFailure");
            tooltip = delegate { return text; };
            return false;
        }

        private static bool Social(Sim actor, Sim target)
        {
            if (target.SimDescription.IsEP11Bot) return false;
            if (!actor.Posture.AllowsNormalSocials() || !target.Posture.AllowsNormalSocials()) return false;
            if (!actor.SimDescription.ShowSocialsOnSim) return false;
            if (!target.SimDescription.IsZombie)
            {
                if (!target.SimDescription.ShowSocialsOnSim) return false;
                if (!target.CanBeSocializedWith || !actor.CanBeSocializedWith) return false;
            }
            if (SocialComponent.IsInServicePreventingSocialization(target)) return false;
            if (target.SimDescription.AssignedRole != null)
            {
                uint role = (uint)target.SimDescription.AssignedRole.Type;
                if (Array.IndexOf(BusyRoles, role) >= 0) return false;
            }
            if (target.Service is GrimReaper) return false;
            IPreventSocialization blocker = target.CurrentInteraction as IPreventSocialization;
            if (blocker != null && !blocker.SocializationAllowed(actor, target)) return false;
            return !target.SimDescription.ChildOrBelow && !target.SimDescription.IsPet;
        }
    }

    internal static class InnateObjectTests
    {
        private const BuffNames StatueBlock = (BuffNames)0x804E0048B3B91840UL;
        private const Slot ConvertSlot = (Slot)0xA820F8A6U;

        internal static bool Allows(InteractionDefinition native, Sim actor, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            System.Type owner = native.GetType().DeclaringType;
            GameObject target = parameters.Target as GameObject;
            if (owner == null || actor == null || target == null || target.HasBeenDestroyed) return false;
            switch (owner.Name)
            {
                case "CastFireBlastTerrain":
                    return GroundTarget(actor, parameters.Hit);
                case "CastIceBlastTerrain":
                    return true;
                case "CastIceBlastPlumbing":
                    if (target.UpgradableComponent != null && target.UpgradableComponent.Unbreakable) return false;
                    return target.Repairable == null || !target.Repairable.Broken;
                case "CastFireBlastOnStatue":
                case "CastSunlightCharmOnStatue":
                    return Statue(actor, target as ISculptureFrozenSim);
                case "MagicallyUpgrade":
                    return Upgrade(native, target);
                case "CastConvert":
                    return target.GetContainedObject(ConvertSlot) == null;
                default:
                    return false;
            }
        }

        private static bool GroundTarget(Sim actor, GameObjectHit hit)
        {
            Lot lot = LotManager.GetLotAtPoint(hit.mPoint);
            if (lot == null || lot.LotId == ulong.MaxValue) return false;
            int type = (int)hit.mType;
            if (type >= 8 && type <= 11) return false;
            Route route = actor.CreateRoute();
            return route != null && route.IsPointRoutable(hit.mPoint);
        }

        private static bool Statue(Sim actor, ISculptureFrozenSim statue)
        {
            Sim frozen = statue == null ? null : statue.GetFrozenSim();
            if (frozen == null || frozen == actor || frozen.BuffManager == null || !frozen.BuffManager.HasElement(StatueBlock)) return false;
            return !frozen.SimDescription.ChildOrBelow && !frozen.SimDescription.IsPet;
        }

        private static bool Upgrade(InteractionDefinition definition, GameObject target)
        {
            FieldInfo selected = definition == null ? null : definition.GetType().GetField("SelectedUpgrade", BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            if (selected == null || target.UpgradableComponent == null) return false;
            if (target.Repairable != null && target.Repairable.Broken) return false;
            int upgrade = Convert.ToInt32(selected.GetValue(definition));
            if (upgrade == 1) return target.Repairable != null && target.Repairable.HasChanceOfBreaking();
            ITelevision television = target as ITelevision;
            return upgrade != 10 || television == null || !television.HasAllChannels;
        }
    }
}

namespace SupernaturalExpanded.Journal
{
    using global::System;
    using global::System.Collections.Generic;
    using global::System.Reflection;
    using global::Sims3.Gameplay.Abstracts;
    using global::Sims3.Gameplay.ActorSystems;
    using global::Sims3.Gameplay.Actors;
    using global::Sims3.Gameplay.Autonomy;
    using global::Sims3.Gameplay.Controllers;
    using global::Sims3.Gameplay.Interactions;
    using global::Sims3.Gameplay.Interfaces;
    using global::Sims3.Gameplay.Objects.Alchemy;
    using global::Sims3.Gameplay.Skills;
    using global::Sims3.Gameplay.Utilities;
    using global::Sims3.SimIFace;
    using global::Sims3.UI.Hud;
    using global::Sims3.UI;

    internal static class SpellKnowledgeGates
    {
        private const BindingFlags StaticFields = BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic;
        private static bool installed;
        private static readonly Dictionary<FieldInfo, InteractionDefinition> originalsByField = new Dictionary<FieldInfo, InteractionDefinition>();
        private static readonly Dictionary<FieldInfo, InteractionDefinition> installedByField = new Dictionary<FieldInfo, InteractionDefinition>();
        private static readonly Dictionary<Type, InteractionDefinition> wrappers = new Dictionary<Type, InteractionDefinition>();
        private static readonly Dictionary<string, TargetSpell.Definition> arcana = new Dictionary<string, TargetSpell.Definition>();
        private static readonly Dictionary<string, TargetSpell.Definition> simCastings = new Dictionary<string, TargetSpell.Definition>();
        private static readonly List<string> SimSpellNames = new List<string>(new string[] { "CastGoodLuckCharm", "CastLoveCharm",
            "CastSunlightCharm", "CastPestilenceCurse", "CastFireBlast", "CastIceBlast", "CastToadify", "CastHauntingCurse",
            "CastMotiveCharm", "CastMotiveCurse" });
        private static readonly Dictionary<InteractionTuning, InteractionTuning> openedTunings = new Dictionary<InteractionTuning, InteractionTuning>();
        private static readonly CommodityKind[] Motives = { CommodityKind.Bladder, CommodityKind.Hunger, CommodityKind.Energy,
            CommodityKind.Hygiene, CommodityKind.Fun, CommodityKind.Social };
        private static readonly FieldInfo SpellLevels = typeof(MagicWand).GetField("kSpellLevels", StaticFields);
        private static readonly FieldInfo CharmLevels = typeof(MagicWand).GetField("kMotiveCharmUnlockLevels", StaticFields);
        private static readonly FieldInfo CurseLevels = typeof(MagicWand).GetField("kMotiveCurseUnlockLevels", StaticFields);

        internal static void Restore()
        {
            foreach (KeyValuePair<FieldInfo, InteractionDefinition> entry in originalsByField)
                if (entry.Key.GetValue(null) == installedByField[entry.Key]) entry.Key.SetValue(null, entry.Value);
            originalsByField.Clear();
            installedByField.Clear();
            wrappers.Clear();
            arcana.Clear();
            simCastings.Clear();
            openedTunings.Clear();
            installed = false;
        }

        internal static bool Installed { get { return installed; } }

        internal static bool UsesArcanaCasting(string name) { return SimSpellNames.Contains(name); }

        internal static TargetSpell.Definition SimCasting(SpellEntry entry)
        {
            TargetSpell.Definition definition;
            return entry != null && simCastings.TryGetValue(entry.Id, out definition) ? definition : null;
        }

        internal static bool InnateCastable(SpellEntry entry)
        {
            return SimCasting(entry) != null || NativeSpellCastable(entry);
        }

        internal static TargetSpell.Definition Casting(string name)
        {
            TargetSpell.Definition definition;
            return arcana.TryGetValue(name, out definition) ? definition : null;
        }

        internal static void Prepare()
        {
            SpellKnowledgeRegistration.Register();
            Guard("Registering Genie Magic", GenieMagicRegistration.Register);
            if (installed) { PrepareGenieAbilities(); return; }
            if (arcana.Count == 0)
            {
                arcana.Add("CastGoodLuckCharm", new TargetSpell.GoodLuckCharm());
                arcana.Add("CastLoveCharm", new TargetSpell.LoveCharm());
                arcana.Add("CastIceBlast", new TargetSpell.IceBlast());
                arcana.Add("CastSunlightCharm", new TargetSpell.SunlightCharm());
                arcana.Add("CastPestilenceCurse", new TargetSpell.PestilenceCurse());
                arcana.Add("CastHauntingCurse", new TargetSpell.HauntingCurse());
            }
            if (simCastings.Count == 0) Guard("Preparing Sim spell castings", PrepareSimCastings);
            foreach (TargetSpell.Definition definition in arcana.Values)
            {
                if (definition.Spell.Stock == null) throw new InvalidOperationException("Missing native casting descriptor.");
            }
            PrepareWrappers();
        }

        private static void PrepareSimCastings()
        {
            Dictionary<string, TargetSpell.Definition> built = new Dictionary<string, TargetSpell.Definition>();
            foreach (TargetSpell.Definition definition in arcana.Values) built[definition.Spell.CatalogEntry.Id] = definition;
            TargetSpell.Definition fire = new TargetSpell.FireBlast();
            TargetSpell.Definition toad = new TargetSpell.Toadify();
            built[fire.Spell.CatalogEntry.Id] = fire;
            built[toad.Spell.CatalogEntry.Id] = toad;
            int[] charmLevels = (int[])CharmLevels.GetValue(null);
            int[] curseLevels = (int[])CurseLevels.GetValue(null);
            foreach (SpellEntry entry in SpellCatalog.Entries)
            {
                if (entry.MotiveIndex < 0 || entry.Learning == SpellLearning.NativeDisabled) continue;
                int[] levels = entry.Category == SpellCategory.Charm ? charmLevels : curseLevels;
                built[entry.Id] = TargetSpell.MotiveSpell.Create(entry, MotiveAt(entry.MotiveIndex), levels[entry.MotiveIndex]);
            }
            foreach (KeyValuePair<string, TargetSpell.Definition> pair in built) simCastings[pair.Key] = pair.Value;
        }

        private static void Guard(string operation, Sims3.UI.Function action)
        {
            try
            {
                action();
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                JournalBootstrap.ReportOnce(operation, error);
            }
        }

        private static void PrepareWrappers()
        {
            List<string> names = new List<string>(SimSpellNames);
            names.AddRange(new string[] { "CastFireBlastTerrain", "CastIceBlastTerrain", "CastIceBlastPlumbing", "CastFireBlastOnStatue",
                "CastSunlightCharmOnStatue", "CastReanimate", "CastConvert", "CastRestoration", "MagicallyUpgrade" });
            List<KeyValuePair<FieldInfo, InteractionDefinition>> originals = new List<KeyValuePair<FieldInfo, InteractionDefinition>>();
            foreach (string name in names)
            {
                Type type = typeof(MagicWand).GetNestedType(name, BindingFlags.Public | BindingFlags.NonPublic);
                FieldInfo singleton = type == null ? null : type.GetField("Singleton", StaticFields);
                if (singleton == null) throw new InvalidOperationException("Missing native spell singleton: " + name);
                originals.Add(new KeyValuePair<FieldInfo, InteractionDefinition>(singleton, (InteractionDefinition)singleton.GetValue(null)));
            }
            FieldInfo apple = typeof(TraitFunctions.ConjureApple).GetField("Singleton", StaticFields);
            if (apple == null) throw new InvalidOperationException("Missing native Conjure Apple singleton.");
            originals.Add(new KeyValuePair<FieldInfo, InteractionDefinition>(apple, (InteractionDefinition)apple.GetValue(null)));
            int wrapped = 0;
            foreach (KeyValuePair<FieldInfo, InteractionDefinition> original in originals)
            {
                if (original.Value != null && original.Value.GetType().DeclaringType == original.Key.DeclaringType &&
                    WrapSingleton(original.Key, original.Value)) wrapped++;
            }
            if (wrapped == 0) throw new InvalidOperationException("No native spell could be wrapped.");
            installed = true;
            PrepareGenieAbilities();
        }

        private static void PrepareGenieAbilities()
        {
            Guard("Wrapping Genie abilities", delegate
            {
                foreach (KeyValuePair<FieldInfo, InteractionDefinition> ability in GenieAbilities.Singletons())
                    if (!(ability.Value is GenieAbilityDefinition) && GenieAbilities.For(ability.Value) != null) WrapSingleton(ability.Key, ability.Value);
            });
        }

        private static bool WrapSingleton(FieldInfo singleton, InteractionDefinition native)
        {
            try
            {
                InteractionDefinition wrapper = Wrap(native);
                singleton.SetValue(null, wrapper);
                originalsByField[singleton] = native;
                installedByField[singleton] = wrapper;
                wrappers[native.GetType()] = wrapper;
                return true;
            }
            catch (ResetException)
            {
                throw;
            }
            catch (Exception error)
            {
                try
                {
                    singleton.SetValue(null, native);
                }
                catch (Exception)
                {
                }
                wrappers.Remove(native.GetType());
                JournalBootstrap.ReportOnce("Wrapping " + native.GetType().FullName, error);
                return false;
            }
        }

        internal static InteractionDefinition Wrap(InteractionDefinition native)
        {
            if (native is KnowledgeSpellDefinition || native is GenieAbilityDefinition) return native;
            if (GenieAbilities.For(native) != null) return GenieAbilities.Wrap(native);
            if (native.GetType().DeclaringType == typeof(TraitFunctions.ConjureApple)) return WrapAbility(native);
            return native is IUsableDuringFire ? WrapFireSpell(native) : WrapSpell(native);
        }

        private static InteractionDefinition WrapAbility(InteractionDefinition native)
        {
            return native is InnateAbilityDefinition ? native : new InnateAbilityDefinition(native);
        }

        private static InteractionDefinition WrapFireSpell(InteractionDefinition native)
        {
            return new FireKnowledgeSpellDefinition(native);
        }

        private static InteractionDefinition WrapSpell(InteractionDefinition native)
        {
            return new KnowledgeSpellDefinition(native);
        }

        internal static void InstallFor(GameObject target)
        {
            if (target == null || target.HasBeenDestroyed) return;
            GenieRain.Install(target as Sims3.Gameplay.Objects.Environment.WeatherStone);
            Replace(target.Interactions);
            if (target.ItemComp != null) Replace(target.ItemComp.InteractionsInventory);
            Sim sim = target as Sim;
            if (sim != null) Replace(sim.SoloInteractions);
            SpellKnowledge.EnsureStarting(sim);
            if (MagicCasters.IsInnateCaster(sim)) Guard("Adding Genie Magic", delegate { MagicCasters.EnsureSkill(sim); });
            if (sim != null) Guard("Updating Magic Hands", delegate { MagicCasters.UpdateHands(sim); });
            if (sim != null) Guard("Adding Genie verbs", delegate { AddGenieVerbs(sim); });
            if (sim != null) Guard("Adding Fairy powers", delegate { FairyVerbs.Install(sim); });
            if (sim != null) Guard("Grouping Fairy actions", delegate { FairyMenu.Install(sim); });
            else Guard("Binding Fairy traps", delegate { FairyMenu.InstallObject(target); });
            if (sim != null) Guard("Adding Homeward", delegate { EnchantedHomeward.Install(sim); });
            else Guard("Adding enchanting", delegate { EnchantObject.Install(target); });
            if (MagicCasters.IsCaster(sim) && sim.InteractionQueue != null)
            {
                List<InteractionInstance> queued = new List<InteractionInstance>(sim.InteractionQueue.InteractionList);
                foreach (InteractionInstance interaction in queued)
                {
                    SpellEntry entry = EntryFor(interaction.InteractionDefinition);
                    if (entry != null && !SpellKnowledge.Knows(sim, entry))
                        sim.InteractionQueue.CancelInteraction(interaction, false);
                }
            }
        }

        private static void AddGenieVerbs(Sim sim)
        {
            sim.AddInteraction(DelicateCasting.Singleton, true);
            sim.AddInteraction(LampRetreat.Singleton, true);
            sim.AddInteraction(HeartsDesire.Singleton, true);
            GenieWishMenu.Install(sim);
            foreach (InteractionDefinition blessing in GenieBlessing.Singletons) sim.AddInteraction(blessing, true);
        }

        private static void Replace(List<InteractionObjectPair> pairs)
        {
            if (pairs == null) return;
            for (int i = 0; i < pairs.Count; i++)
            {
                InteractionObjectPair pair = pairs[i];
                if (pair == null || pair.InteractionDefinition == null || pair is KnowledgePair) continue;
                InteractionDefinition native = NativeOf(pair.InteractionDefinition);
                InteractionDefinition wrapper;
                if (native != null)
                {
                    InteractionTuning tuning = new InteractionObjectPair(native, pair.Target).Tuning;
                    if (InnateCastable(EntryFor(native))) tuning = OpenTuning(tuning);
                    pairs[i] = new KnowledgePair(pair.InteractionDefinition, pair.Target, tuning);
                }
                else if (wrappers.TryGetValue(pair.InteractionDefinition.GetType(), out wrapper))
                {
                    InteractionTuning tuning = pair.Tuning;
                    if (InnateCastable(EntryFor(pair.InteractionDefinition))) tuning = OpenTuning(tuning);
                    pairs[i] = new KnowledgePair(wrapper, pair.Target, tuning);
                }
            }
        }

        private static InteractionTuning OpenTuning(InteractionTuning tuning)
        {
            if (tuning == null || tuning.Availability == null) return tuning;
            InteractionTuning copy;
            if (openedTunings.TryGetValue(tuning, out copy)) return copy;
            copy = (InteractionTuning)NativeSpellCosts.CloneMethod.Invoke(tuning, null);
            Availability availability = (Availability)NativeSpellCosts.CloneMethod.Invoke(tuning.Availability, null);
            copy.Availability = availability;
            OccultTypes innate = OccultTypes.Fairy | OccultTypes.Genie;
            if (availability.OccultRestrictionType == OccultRestrictionType.Inclusive) availability.OccultRestrictions |= innate;
            else if (availability.OccultRestrictionType == OccultRestrictionType.Exclusive) availability.OccultRestrictions &= ~innate;
            if (availability.SkillThresholdType == SkillNames.Spellcasting) availability.SkillThresholdType = SkillNames.None;
            openedTunings.Add(tuning, copy);
            return copy;
        }

        private static bool IsSimSpell(InteractionDefinition native)
        {
            Type owner = native == null ? null : native.GetType().DeclaringType;
            return owner != null && SimSpellNames.Contains(owner.Name);
        }

        private static InteractionDefinition NativeOf(InteractionDefinition definition)
        {
            KnowledgeSpellDefinition spell = definition as KnowledgeSpellDefinition;
            if (spell != null) return spell.Native;
            InnateAbilityDefinition ability = definition as InnateAbilityDefinition;
            if (ability != null) return ability.Native;
            GenieAbilityDefinition genie = definition as GenieAbilityDefinition;
            return genie == null ? null : genie.Native;
        }

        internal static SpellEntry EntryFor(InteractionDefinition definition)
        {
            KnowledgeSpellDefinition wrapper = definition as KnowledgeSpellDefinition;
            if (wrapper != null) definition = wrapper.Native;
            NativeSpellCast.Definition innateCast = definition as NativeSpellCast.Definition;
            if (innateCast != null) definition = innateCast.Native;
            if (definition == null) return null;
            Type owner = definition.GetType().DeclaringType;
            if (owner == null || owner.DeclaringType != typeof(MagicWand)) return null;
            string name = owner.Name;
            if (name == "CastFireBlastTerrain" || name == "CastFireBlastOnStatue") name = "CastFireBlast";
            if (name == "CastIceBlastTerrain" || name == "CastIceBlastPlumbing") name = "CastIceBlast";
            if (name == "CastSunlightCharmOnStatue") name = "CastSunlightCharm";
            CommodityKind motive = CommodityKind.None;
            MagicWand.CastMotiveCharm.Definition charm = definition as MagicWand.CastMotiveCharm.Definition;
            MagicWand.CastMotiveCurse.Definition curse = definition as MagicWand.CastMotiveCurse.Definition;
            if (charm != null) motive = charm.mMotiveAffected;
            if (curse != null) motive = curse.mMotiveAffected;
            if (motive == CommodityKind.VampireThirst) motive = CommodityKind.Hunger;
            foreach (SpellEntry entry in SpellCatalog.Entries)
            {
                if (entry.NativeClass != name) continue;
                if (entry.MotiveIndex < 0 || MotiveAt(entry.MotiveIndex) == motive) return entry;
            }
            return null;
        }

        internal static InteractionDefinition Implementation(InteractionDefinition native, Sim actor)
        {
            SpellEntry entry = EntryFor(native);
            if (MagicCasters.IsInnateCaster(actor))
            {
                if (!SpellKnowledge.Knows(actor, entry)) return null;
                if (IsSimSpell(native)) return SimCasting(entry);
                if (!NativeSpellCastable(entry)) return null;
                return new NativeSpellCast.Definition(native);
            }
            if (!CastingContext.IsWitch(actor)) return native;
            if (!SpellKnowledge.Knows(actor, entry)) return null;
            Type owner = native.GetType().DeclaringType;
            TargetSpell.Definition casting = owner == null ? null : Casting(owner.Name);
            if (casting == null && IsSimSpell(native)) casting = SimCasting(entry);
            if (casting != null) return casting;
            return entry == null ? native : new NativeSpellCast.Definition(native);
        }

        private static CommodityKind MotiveAt(int index)
        {
            return Motives[index];
        }

        internal static InteractionTestResult TestNative(InteractionDefinition native, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            Sim actor = parameters.Actor as Sim;
            if (MagicCasters.IsInnateCaster(actor))
            {
                return TestInnate(native, actor, ref parameters, ref tooltip) ? InteractionTestResult.Pass : InteractionTestResult.Def_TestFailed;
            }
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(native);
            if (!CastingContext.IsWitch(actor)) return native.Test(ref original, ref tooltip);
            SpellEntry entry = EntryFor(native);
            if (entry == null || !SpellKnowledge.Knows(actor, entry)) return InteractionTestResult.Def_TestFailed;
            bool hands = IsSimSpell(native) && !MagicWand.HasWand(actor) && CastingContext.HasPracticallyMagic(actor);
            OccultWitch witch = hands ? actor.OccultManager.GetOccultType(OccultTypes.Witch) as OccultWitch : null;
            bool wasCasting = witch != null && witch.IsCastingSpell;
            try
            {
                if (witch != null) witch.IsCastingSpell = true;
                using (new AvailabilityScope(false)) return native.Test(ref original, ref tooltip);
            }
            finally
            {
                if (witch != null) witch.IsCastingSpell = wasCasting;
            }
        }

        private static bool TestInnate(InteractionDefinition native, Sim actor, ref InteractionInstanceParameters parameters,
            ref GreyedOutTooltipCallback tooltip)
        {
            SpellEntry entry = EntryFor(native);
            Sim target = parameters.Target as Sim;
            if (target != null)
            {
                TargetSpell.Definition casting = SimCasting(entry);
                return casting != null && InnateSpellTests.Allows(casting.Spell, actor, target, ref tooltip);
            }
            if (!NativeSpellCastable(entry) || !SpellKnowledge.Knows(actor, entry)) return false;
            CastingRules rules = MagicCasters.ReadRules(actor);
            MagicSpell spell = MagicSpell.For(entry);
            if (MagicCasters.AvailablePower(actor, rules) + 0.005f < rules.FinalCost(entry.Cost, spell, 1f))
            {
                tooltip = rules.Caster == CasterKind.Genie ? GenieMenu.SilentUnavailable :
                    InteractionInstance.CreateTooltipCallback(JournalText.Get("Arcana.Cast.NotEnoughPower"));
                return false;
            }
            return InnateObjectTests.Allows(native, actor, ref parameters, ref tooltip);
        }

        private static bool NativeSpellCastable(SpellEntry entry)
        {
            if (entry == null) return false;
            return entry.Id == "fire_blast" || entry.Id == "ice_blast" || entry.Id == "sunlight" || entry.Id == "upgrade" || entry.Id == "conversion";
        }

        private sealed class AvailabilityScope : IDisposable
        {
            private readonly FieldInfo[] fields;
            private readonly int[][] originals;
            private int replaced;
            internal AvailabilityScope(bool motives)
            {
                fields = motives ? new FieldInfo[] { SpellLevels, CharmLevels, CurseLevels } : new FieldInfo[] { SpellLevels };
                originals = new int[fields.Length][];
                try
                {
                    for (; replaced < fields.Length; replaced++)
                    {
                        originals[replaced] = (int[])fields[replaced].GetValue(null);
                        fields[replaced].SetValue(null, new int[originals[replaced].Length]);
                    }
                }
                catch { Dispose(); throw; }
            }
            public void Dispose()
            {
                while (replaced > 0)
                {
                    replaced--;
                    fields[replaced].SetValue(null, originals[replaced]);
                }
            }
        }

        internal static void Expand(InteractionDefinition native, InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            Sim sim = actor as Sim;
            bool caster = MagicCasters.IsCaster(sim);
            bool charms = native is MagicWand.CastMotiveCharm.Definition;
            if ((charms || native is MagicWand.CastMotiveCurse.Definition) && MagicCasters.IsInnateCaster(sim))
            {
                AddInnateMotives(charms ? SpellCategory.Charm : SpellCategory.Curse, pair.Target, expanded);
            }
            else if (caster)
            {
                using (new AvailabilityScope(true)) native.AddInteractions(new InteractionObjectPair(native, pair.Target), actor, expanded);
            }
            else native.AddInteractions(new InteractionObjectPair(native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
            {
                SpellEntry entry = EntryFor(item.InteractionDefinition);
                if (caster && (entry == null || !SpellKnowledge.Knows(sim, entry))) continue;
                MagicWand.CastMotiveCharm.Definition charm = item.InteractionDefinition as MagicWand.CastMotiveCharm.Definition;
                MagicWand.CastMotiveCurse.Definition curse = item.InteractionDefinition as MagicWand.CastMotiveCurse.Definition;
                if (entry != null && entry.MotiveIndex >= 0)
                {
                    if (charm != null) charm.mSpellLevel = ((int[])CharmLevels.GetValue(null))[entry.MotiveIndex];
                    if (curse != null) curse.mSpellLevel = ((int[])CurseLevels.GetValue(null))[entry.MotiveIndex];
                }
                if (InnateCastable(entry)) OpenTuning(item.Tuning);
                results.Add(new KnowledgePair(Wrap(item.InteractionDefinition), item.Target, item.Tuning));
            }
        }

        private static void AddInnateMotives(SpellCategory category, IGameObject target, List<InteractionObjectPair> expanded)
        {
            foreach (SpellEntry entry in SpellCatalog.Entries)
            {
                if (entry.MotiveIndex < 0 || entry.Category != category) continue;
                TargetSpell.Definition casting = SimCasting(entry);
                if (casting != null) expanded.Add(new InteractionObjectPair(casting.Spell.Stock, target));
            }
        }
    }

    internal sealed class KnowledgePair : InteractionObjectPair
    {
        internal KnowledgePair(InteractionDefinition definition, IGameObject target, InteractionTuning tuning) : base(definition, target, tuning) { }
    }

    [Persistable]
    internal class KnowledgeSpellDefinition : InteractionDefinition, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
    {
        internal InteractionDefinition Native;
        internal KnowledgeSpellDefinition(InteractionDefinition native) { Native = native; }
        public InteractionVisualTypes GetVisualType { get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; } }
        public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public string[] GetPath(bool female) { return Native.GetPath(female); }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        { return Native.GetInteractionName(actor, target, new InteractionObjectPair(Native, target)); }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); return Native.GetInteractionName(ref original); }
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        { return SpellKnowledgeGates.TestNative(Native, ref parameters, ref tooltip); }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        { SpellKnowledgeGates.Expand(Native, pair, actor, results); }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            Sim actor = parameters.Actor as Sim;
            InteractionDefinition implementation = SpellKnowledgeGates.Implementation(Native, actor);
            if (implementation == null) return null;
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(implementation);
            original.SetInteractionObjectPair(new KnowledgePair(implementation, parameters.Target,
                new InteractionObjectPair(Native, parameters.Target).Tuning));
            return implementation.CreateInstanceFromParameters(ref original);
        }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        {
            InteractionInstanceParameters parameters = new InteractionInstanceParameters(new InteractionObjectPair(Native, target), actor, priority, autonomous, cancellable);
            return CreateInstanceFromParameters(ref parameters);
        }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            InteractionDefinition implementation = SpellKnowledgeGates.Implementation(Native, actor as Sim);
            if (implementation == null) return null;
            if (!(implementation is NativeSpellCast.Definition))
            {
                InteractionObjectPair.sTuningCache[new Pair<Type, Type>(implementation.GetType(), target.GetType())]
                    = new InteractionObjectPair(Native, target).Tuning;
            }
            return implementation.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); Native.PopulatePieMenuPicker(ref original, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native.GetPickerTitleDelegate(); }
    }

    [Persistable]
    internal sealed class FireKnowledgeSpellDefinition : KnowledgeSpellDefinition, IUsableDuringFire
    {
        internal FireKnowledgeSpellDefinition(InteractionDefinition native) : base(native) { }
    }

    [Persistable]
    internal sealed class InnateAbilityDefinition : InteractionDefinition, ISoloInteractionDefinition, IHasTraitIcon, IHasMenuPathIcon, IOverridesVisualType
    {
        internal InteractionDefinition Native;
        internal InnateAbilityDefinition(InteractionDefinition native) { Native = native; }
        public InteractionVisualTypes GetVisualType { get { IOverridesVisualType provider = Native as IOverridesVisualType; return provider == null ? InteractionVisualTypes.Standard : provider.GetVisualType; } }
        public ResourceKey GetTraitIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public ResourceKey GetPathIcon(Sim sim, GameObject target) { return OccultActionIcons.For(sim); }
        public string[] GetPath(bool female) { return Native.GetPath(female); }
        public string GetInteractionName(IActor actor, IGameObject target, InteractionObjectPair pair)
        { return Native.GetInteractionName(actor, target, new InteractionObjectPair(Native, target)); }
        public string GetInteractionName(ref InteractionInstanceParameters parameters)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); return Native.GetInteractionName(ref original); }
        public InteractionTestResult Test(ref InteractionInstanceParameters parameters, ref GreyedOutTooltipCallback tooltip)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); return Native.Test(ref original, ref tooltip); }
        public void AddInteractions(InteractionObjectPair pair, IActor actor, List<InteractionObjectPair> results)
        {
            List<InteractionObjectPair> expanded = new List<InteractionObjectPair>();
            Native.AddInteractions(new InteractionObjectPair(Native, pair.Target), actor, expanded);
            foreach (InteractionObjectPair item in expanded)
                results.Add(new KnowledgePair(SpellKnowledgeGates.Wrap(item.InteractionDefinition), item.Target, item.Tuning));
        }
        public InteractionInstance CreateInstanceFromParameters(ref InteractionInstanceParameters parameters)
        {
            InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native);
            original.SetInteractionObjectPair(new KnowledgePair(Native, parameters.Target, new InteractionObjectPair(Native, parameters.Target).Tuning));
            InteractionInstance instance = Native.CreateInstanceFromParameters(ref original);
            NativeSpellCosts.UseFixedAppleCost(instance, parameters.Actor as Sim);
            return instance;
        }
        public InteractionInstance CreateInstance(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous, bool cancellable)
        {
            InteractionInstanceParameters parameters = new InteractionInstanceParameters(new InteractionObjectPair(Native, target), actor, priority, autonomous, cancellable);
            return CreateInstanceFromParameters(ref parameters);
        }
        public InteractionInstance CreateInstanceWithCallbacks(IGameObject target, IActor actor, InteractionPriority priority, bool autonomous,
            bool cancellable, Callback started, Callback completed, Callback failed)
        {
            InteractionInstance instance = Native.CreateInstanceWithCallbacks(target, actor, priority, autonomous, cancellable, started, completed, failed);
            NativeSpellCosts.UseFixedAppleCost(instance, actor as Sim);
            return instance;
        }
        public void PopulatePieMenuPicker(ref InteractionInstanceParameters parameters, out List<ObjectPicker.TabInfo> tabs,
            out List<ObjectPicker.HeaderInfo> headers, out int selectable)
        { InteractionInstanceParameters original = parameters.CloneForNewInteraction(Native); Native.PopulatePieMenuPicker(ref original, out tabs, out headers, out selectable); }
        public MenuItem.ObjectPickerTitleDelegate GetPickerTitleDelegate() { return Native.GetPickerTitleDelegate(); }
    }
}
