using TorannMagic.AetherFlow;
using UnityEngine;

namespace TorannMagic.AetherRealms
{
    public sealed class AetherRealmProfile
    {
        public readonly int FluidSlot;
        public readonly string LabelKey;
        public readonly string DescKey;
        public readonly string ArrivalTextKey;
        public readonly Color TintColor;
        public readonly string PrimaryCrystalDef;
        public readonly int PrimaryCrystalCount;
        public readonly int MagicyteClusters;
        public readonly int GuardianCount;
        public readonly float AmbientDensity;
        public readonly float AmbientImpurityLevel;
        public readonly string[] GuaranteedAtlasDefs;
        public readonly string BonusResourceDef;
        public readonly int BonusResourceCount;
        public readonly string[] RareBookDefs;

        // Distinct lighting / sky target palette
        public readonly Color SkyColor;
        public readonly Color SkyOverlayColor;
        public readonly Color ShadowColor;
        public readonly float SkyGlow;
        public readonly float SkySaturation;

        // Terrain & flora theme
        public readonly string OuterTerrainDef;
        public readonly string PlazaTerrainDef;
        public readonly string WallRockDef;
        public readonly bool ScatterWildFlora;

        // Mutated RimWorld animal roster & aspect hediff
        public readonly string MutantHediffDef;
        public readonly string[] MutantAnimalKinds;
        public readonly int RoamingMutantCount;

        // Rift-opening breach emergence (native creatures, incl. larger beasts, NEVER the boss!)
        public readonly int EmergenceCount;
        public readonly string[] EmergenceLargeKinds;

        // Optional Anomaly mini-boss (with alpha fallback if Anomaly DLC is absent)
        public readonly string MiniBossKind;
        public readonly int MiniBossDropCrystalCount;
        public readonly string MiniBossAtlasDropDef;

        public AetherRealmProfile(
            int fluidSlot,
            string labelKey,
            string descKey,
            string arrivalTextKey,
            Color tintColor,
            string primaryCrystalDef,
            int primaryCrystalCount,
            int magicyteClusters,
            int guardianCount,
            float ambientDensity,
            float ambientImpurityLevel,
            string[] guaranteedAtlasDefs,
            string[] rareBookDefs,
            Color skyColor,
            Color skyOverlayColor,
            Color shadowColor,
            float skyGlow,
            float skySaturation,
            string outerTerrainDef,
            string plazaTerrainDef,
            string wallRockDef,
            bool scatterWildFlora,
            string mutantHediffDef,
            string[] mutantAnimalKinds,
            int roamingMutantCount,
            int emergenceCount,
            string[] emergenceLargeKinds,
            string miniBossKind = null,
            int miniBossDropCrystalCount = 3,
            string miniBossAtlasDropDef = null,
            string bonusResourceDef = null,
            int bonusResourceCount = 0)
        {
            FluidSlot = fluidSlot;
            LabelKey = labelKey;
            DescKey = descKey;
            ArrivalTextKey = arrivalTextKey;
            TintColor = tintColor;
            PrimaryCrystalDef = primaryCrystalDef;
            PrimaryCrystalCount = primaryCrystalCount;
            MagicyteClusters = magicyteClusters;
            GuardianCount = guardianCount;
            AmbientDensity = ambientDensity;
            AmbientImpurityLevel = ambientImpurityLevel;
            GuaranteedAtlasDefs = guaranteedAtlasDefs;
            RareBookDefs = rareBookDefs;
            SkyColor = skyColor;
            SkyOverlayColor = skyOverlayColor;
            ShadowColor = shadowColor;
            SkyGlow = skyGlow;
            SkySaturation = skySaturation;
            OuterTerrainDef = outerTerrainDef;
            PlazaTerrainDef = plazaTerrainDef;
            WallRockDef = wallRockDef;
            ScatterWildFlora = scatterWildFlora;
            MutantHediffDef = mutantHediffDef;
            MutantAnimalKinds = mutantAnimalKinds;
            RoamingMutantCount = roamingMutantCount;
            EmergenceCount = emergenceCount;
            EmergenceLargeKinds = emergenceLargeKinds;
            MiniBossKind = miniBossKind;
            MiniBossDropCrystalCount = miniBossDropCrystalCount;
            MiniBossAtlasDropDef = miniBossAtlasDropDef;
            BonusResourceDef = bonusResourceDef;
            BonusResourceCount = bonusResourceCount;
        }
    }

    public static class AetherRealmProfiles
    {
        public static readonly AetherRealmProfile Pure = new AetherRealmProfile(
            fluidSlot: -1,
            labelKey: "TM_AR_Realm_Pure",
            descKey: "TM_AR_Realm_PureDesc",
            arrivalTextKey: "TM_AR_Arrival_Pure",
            tintColor: new Color(0.45f, 0.85f, 1.00f),
            primaryCrystalDef: "TM_ManaCrystal_Pure",
            primaryCrystalCount: 6,
            magicyteClusters: 6,
            guardianCount: 2,
            ambientDensity: 1.45f,
            ambientImpurityLevel: 0f,
            guaranteedAtlasDefs: new[] { "TM_AtlasAxiomFragment", "TM_DevelopmentNotes" },
            rareBookDefs: new[] { "BookOfArcanist", "BookOfChronomancer", "BookOfEnchanter" },
            skyColor: new Color(0.62f, 0.86f, 1.00f),
            skyOverlayColor: new Color(0.84f, 0.94f, 1.00f),
            shadowColor: new Color(0.46f, 0.62f, 0.78f),
            skyGlow: 0.86f,
            skySaturation: 1.08f,
            outerTerrainDef: "Soil",
            plazaTerrainDef: "FlagstoneSlate",
            wallRockDef: "Slate",
            scatterWildFlora: false,
            mutantHediffDef: "TM_AR_Mutant_PureHD",
            mutantAnimalKinds: new[] { "Wolf_Timber", "Lynx", "Elk", "Caribou", "Bear_Grizzly" },
            roamingMutantCount: 15,
            emergenceCount: 2,
            emergenceLargeKinds: new[] { "Caribou", "Elk", "Bear_Grizzly" },
            miniBossKind: "Gorehulk",
            miniBossDropCrystalCount: 3,
            miniBossAtlasDropDef: "TM_AtlasAxiomFragment",
            bonusResourceDef: "Jade",
            bonusResourceCount: 25);

        public static readonly AetherRealmProfile Anima = new AetherRealmProfile(
            fluidSlot: TMAetherImpurityRegistry.SlotAnimaGrace,
            labelKey: "TM_AR_Realm_Anima",
            descKey: "TM_AR_Realm_AnimaDesc",
            arrivalTextKey: "TM_AR_Arrival_Anima",
            tintColor: new Color(0.42f, 0.96f, 0.84f),
            primaryCrystalDef: "TM_ManaCrystal_Anima",
            primaryCrystalCount: 7,
            magicyteClusters: 5,
            guardianCount: 2,
            ambientDensity: 1.55f,
            ambientImpurityLevel: 0.45f,
            guaranteedAtlasDefs: new[] { "TM_AtlasKnowledgeSeal", "TM_AetherCodex" },
            rareBookDefs: new[] { "BookOfDruid", "BookOfShamanism", "BookOfPriest" },
            skyColor: new Color(0.56f, 1.00f, 0.84f),
            skyOverlayColor: new Color(0.76f, 1.00f, 0.90f),
            shadowColor: new Color(0.34f, 0.64f, 0.52f),
            skyGlow: 0.90f,
            skySaturation: 1.15f,
            outerTerrainDef: "SoilRich",
            plazaTerrainDef: "FlagstoneMarble",
            wallRockDef: "Marble",
            scatterWildFlora: true,
            mutantHediffDef: "TM_AR_Mutant_AnimaHD",
            mutantAnimalKinds: new[] { "Deer", "Fox_Red", "Cougar", "Bear_Grizzly", "Megasloth" },
            roamingMutantCount: 18,
            emergenceCount: 3,
            emergenceLargeKinds: new[] { "Megasloth", "Bear_Grizzly" },
            miniBossKind: "Bulbfreak",
            miniBossDropCrystalCount: 3,
            miniBossAtlasDropDef: "TM_AtlasKnowledgeSeal",
            bonusResourceDef: "MedicineHerbal",
            bonusResourceCount: 15);

        public static readonly AetherRealmProfile Wild = new AetherRealmProfile(
            fluidSlot: TMAetherImpurityRegistry.SlotWildSurge,
            labelKey: "TM_AR_Realm_Wild",
            descKey: "TM_AR_Realm_WildDesc",
            arrivalTextKey: "TM_AR_Arrival_Wild",
            tintColor: new Color(0.84f, 0.44f, 1.00f),
            primaryCrystalDef: "TM_ManaCrystal_Wild",
            primaryCrystalCount: 8,
            magicyteClusters: 9,
            guardianCount: 3,
            ambientDensity: 1.85f,
            ambientImpurityLevel: 0.50f,
            guaranteedAtlasDefs: new[] { "TM_AtlasAxiomFragment", "TM_AtlasCoreShard" },
            rareBookDefs: new[] { "BookOfStormBorn", "BookOfChaos", "BookOfInnerFire" },
            skyColor: new Color(0.86f, 0.54f, 1.00f),
            skyOverlayColor: new Color(0.92f, 0.72f, 1.00f),
            shadowColor: new Color(0.54f, 0.34f, 0.72f),
            skyGlow: 0.78f,
            skySaturation: 1.20f,
            outerTerrainDef: "Sand",
            plazaTerrainDef: "FlagstoneGranite",
            wallRockDef: "Granite",
            scatterWildFlora: false,
            mutantHediffDef: "TM_AR_Mutant_WildHD",
            mutantAnimalKinds: new[] { "Warg", "Lynx", "Cougar", "Rhinoceros", "Boomalope" },
            roamingMutantCount: 16,
            emergenceCount: 3,
            emergenceLargeKinds: new[] { "Rhinoceros", "Boomalope" },
            miniBossKind: "Chimera",
            miniBossDropCrystalCount: 4,
            miniBossAtlasDropDef: "TM_AtlasCoreShard",
            bonusResourceDef: "Plasteel",
            bonusResourceCount: 30);

        public static readonly AetherRealmProfile Necrotic = new AetherRealmProfile(
            fluidSlot: TMAetherImpurityRegistry.SlotNecrotic,
            labelKey: "TM_AR_Realm_Necrotic",
            descKey: "TM_AR_Realm_NecroticDesc",
            arrivalTextKey: "TM_AR_Arrival_Necrotic",
            tintColor: new Color(0.32f, 0.88f, 0.54f),
            primaryCrystalDef: "TM_ManaCrystal_Necrotic",
            primaryCrystalCount: 7,
            magicyteClusters: 7,
            guardianCount: 3,
            ambientDensity: 1.40f,
            ambientImpurityLevel: 0.48f,
            guaranteedAtlasDefs: new[] { "TM_AtlasKnowledgeSeal", "TM_DevelopmentNotes" },
            rareBookDefs: new[] { "BookOfNecromancer", "BookOfHemomancy", "BookOfDemons" },
            skyColor: new Color(0.52f, 0.82f, 0.60f),
            skyOverlayColor: new Color(0.70f, 0.88f, 0.72f),
            shadowColor: new Color(0.28f, 0.44f, 0.34f),
            skyGlow: 0.64f,
            skySaturation: 0.78f,
            outerTerrainDef: "Gravel",
            plazaTerrainDef: "FlagstoneSlate",
            wallRockDef: "Slate",
            scatterWildFlora: false,
            mutantHediffDef: "TM_AR_Mutant_NecroticHD",
            mutantAnimalKinds: new[] { "Wolf_Timber", "WildBoar", "Cobra", "Warg", "Bear_Grizzly" },
            roamingMutantCount: 16,
            emergenceCount: 3,
            emergenceLargeKinds: new[] { "Bear_Grizzly", "Warg" },
            miniBossKind: "Dreadmeld",
            miniBossDropCrystalCount: 4,
            miniBossAtlasDropDef: "TM_AtlasKnowledgeSeal",
            bonusResourceDef: "Gold",
            bonusResourceCount: 35);

        public static readonly AetherRealmProfile Void = new AetherRealmProfile(
            fluidSlot: TMAetherImpurityRegistry.SlotVoidHaze,
            labelKey: "TM_AR_Realm_Void",
            descKey: "TM_AR_Realm_VoidDesc",
            arrivalTextKey: "TM_AR_Arrival_Void",
            tintColor: new Color(0.90f, 0.28f, 0.42f),
            primaryCrystalDef: "TM_ManaCrystal_Void",
            primaryCrystalCount: 9,
            magicyteClusters: 10,
            guardianCount: 4,
            ambientDensity: 1.65f,
            ambientImpurityLevel: 0.55f,
            guaranteedAtlasDefs: new[] { "TM_AtlasCoreShard", "TM_AtlasKnowledgeSeal", "TM_AetherCodex" },
            rareBookDefs: new[] { "BookOfChronomancer", "BookOfChaos", "BookOfDemons", "BookOfSummoner" },
            skyColor: new Color(0.88f, 0.38f, 0.54f),
            skyOverlayColor: new Color(0.90f, 0.54f, 0.68f),
            shadowColor: new Color(0.46f, 0.20f, 0.32f),
            skyGlow: 0.58f,
            skySaturation: 0.96f,
            outerTerrainDef: "Slate_Rough",
            plazaTerrainDef: "FlagstoneSlate",
            wallRockDef: "Slate",
            scatterWildFlora: false,
            mutantHediffDef: "TM_AR_Mutant_VoidHD",
            mutantAnimalKinds: new[] { "Panther", "Warg", "Wolf_Arctic", "Megaspider", "Spelopede" },
            roamingMutantCount: 18,
            emergenceCount: 4,
            emergenceLargeKinds: new[] { "Megaspider", "Warg", "Panther" },
            miniBossKind: "Devourer",
            miniBossDropCrystalCount: 5,
            miniBossAtlasDropDef: "TM_AtlasCoreShard",
            bonusResourceDef: "Uranium",
            bonusResourceCount: 35);

        public static AetherRealmProfile ForSlot(int impuritySlot)
        {
            return impuritySlot switch
            {
                0 => Necrotic,
                1 => Wild,
                2 => Anima,
                3 => Void,
                _ => Pure
            };
        }
    }
}
