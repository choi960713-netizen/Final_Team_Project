using UnityEditor;
using UnityEngine;
using KTS;
using System.Collections.Generic;
namespace KTS.Editor
{
    // 완전한 상태의 감정가(G). 이미 파손된 모델은 가격표보다 파손 설정을 우선한다.
    public static class CargoAppraisal
    {
        static readonly Dictionary<string,int> Prices = new();
        static void Group(int value, string keys)
        {
            foreach (var key in keys.Split(' ')) Prices.Add(key, value);
        }
        static CargoAppraisal()
        {
            Group(4,"LooseFolio LooseCodex0 LooseCodex2 OpenLeatherJournal");
            Group(8,"LooseCodex1"); Group(12,"LooseCodex3");
            Group(5,"RottenFoodBasketWicker");
            Group(15,"FallenPillows WoodenBucketOld TableCandle");
            Group(24,"LooseQuilt0 LooseQuilt1 TinBucketMopSet");
            Group(36,"LaundryBasketLinens AntiqueBottle");
            Group(48,"WoodenCrate PottedPlantBushy WoodenLantern");
            Group(60,"WoodBarrel CeramicJug PottedPlantTall");
            Group(72,"CarvedStool CastDown0 CastDown2 CastDown4 FallenChair VintageSchoolChair");
            Group(90,"Seat0 Seat3 Seat5 AntiqueMetalJug");
            Group(105,"DiningChair Seat1 Seat4 BrassGoblet CeramicVaseRound");
            Group(125,"Seat2 CeramicUrn OilLampVictorian WashTubWashboardAntique VintageSuitcase");
            Group(145,"AntiqueBinoculars VintageSchoolDesk WallClock CueRackVictorian Nightstand StoneCatStatue");
            Group(165,"TravelTrunk Portmanteau0 Portmanteau1 FancyPictureFrameM Salon2");
            Group(185,"Salon0 TeaTable PianoBenchVictorian PorcelainHorse AntiqueTelephoneClock");
            Group(205,"Vessel0 Vessel3 BrassVaseTall SilverTeapotSet FramedPortrait");
            Group(220,"PortraitMistyForest PortraitStillLifeDecay WashstandBasinPitcher RockingHorseAntique");
            Group(245,"Vessel1 Vessel2 Vessel4 VictorianCoffeeTable Salon1 PortraitStormyShipwreck");
            Group(275,"ClothesDryingRackWooden PortraitHauntedCastleWide HallwayConsole DressingMirror");
            Group(310,"ChairWingbackArmchair VelvetArmchair ServingCartVictorianBrass RemovalCrates");
            Group(350,"RolledCarpets0 RolledCarpets1 UtilityShelfCleaningSupplies PortraitLordSimmonsTall PortraitMourningLady WritingDesk");
            Group(380,"TravelCases DeskMaidSmallOakB DeskMaidSmallPineC DeskServantSmallA DeskServantSmallB DeskServantSmallC DeskServantSmallD AntiqueBarberChair");
            Group(410,"FoldingScreen ShroudedFurnitureSheet StorageShelfFoldedLinens PantryRackBurlapSacks ButcherBlockTableCleaver DresserTallboy");
            Group(445,"DeskChildStudyAntique MediciUrn VictorianDollhouseCreepy ToyChestPorcelainDollBlocks DresserWideVanity ChairGothicThrone");
            Group(480,"ChoirPew WorkShelfArtSupplies BedIronSingle LaundryEnsembleCopperBoiler ConsoleOakSideboard DiningTable");
            Group(515,"BedMaidCastIronB BedMaidWoodenSingleC BedServantBrassC BedServantIronA BedServantOakB BedServantWalnutD DownedHarness BookcaseTallSlim");
            Group(555,"VigilScreen0 VigilScreen1 ArtistEaselHauntedCanvas StatueBronzeHorse StatueBronzeBull StatueCarvedLion BustMarbleRenaissance Archive");
            Group(600,"ChevalMirror PierMirror ConsoleMarbleHalfMoon ConsoleCarvedGargoyle PokerTableOctagon WardrobeCarvedDouble BookcaseDisplayShelves AntiqueCommodeWide");
            Group(655,"GothicCommode BedChildCarvedGothic SculptorWorkbenchTools Scriptorium2 BookcaseGothicArchL VelvetSettee");
            Group(710,"DrawingRoomChaise BedVictorianDouble WardrobeGothicArch ButlerDeskRollTopLedger VeiledStoneStatue CorridorShroudedStatueTall");
            Group(780,"WardrobeMirroredVictorian SofaChesterfieldLeather GrandfatherClock GramophoneVictorianHorn WroughtIronChandelier");
            Group(850,"CabinetOfCuriosities RecRoomLiquorBarCabinet BlackGuard Sentinel");
            Group(920,"Archivist Orison Vigil Mourner LibCenterPartnersDeskSet");
            Group(990,"LadyVanityTriMirrorBoudoir LadyDeskSecretaireMahogany MasterDeskExecutiveInlay");
            Group(1080,"CorridorReliquaryDisplayCase SculptureWeepingAngelUnfinished");
            Group(1250,"RegencyBilliards"); Group(1500,"GrandPianoVictorian");
        }

        public static void Apply(SerializedObject data, int condition = 0)
        {
            string key = data.FindProperty("itemName").stringValue.Replace("_","").Replace(" ","");
            var size=(ItemSize)data.FindProperty("itemSize").enumValueIndex;
            bool broken=data.FindProperty("startsBroken").boolValue;
            bool book=key.StartsWith("LooseCodex") || key=="LooseFolio" || key=="OpenLeatherJournal";
            if(book)
            {
                data.FindProperty("itemSize").enumValueIndex=(int)ItemSize.Small;
                data.FindProperty("weight").floatValue=key=="LooseCodex3"?2.1f:key=="LooseCodex1"?1.4f:.7f;
            }
            int price;
            if (broken) price=0;
            else if (key=="Box") price=size==ItemSize.Small?55:size==ItemSize.Medium?155:360;
            else if (!Prices.TryGetValue(key,out price)) throw new System.InvalidOperationException("가격표 누락 "+key);
            data.FindProperty("value").intValue=price;
            bool fragile=System.Text.RegularExpressions.Regex.IsMatch(key,"Mirror|Vessel|Urn|Ceramic|Glass|Porcelain|Bottle|Vase|Teapot|Gramophone|Clock|Vanity|Curiosities");
            bool solid=System.Text.RegularExpressions.Regex.IsMatch(key,"Guard|Sentinel|Bronze|Iron|Stone|Barrel|Crate|Pew|Harness|Statue|Metal|Brass|Bust");
            // 손상도는 100점 기준으로 통일하고 재질별 충돌 및 끌기 피해를 조절한다.
            data.FindProperty("wallDamage").intValue=fragile?9:solid?3:book?2:5;
            data.FindProperty("safeImpactSpeed").floatValue=fragile?5.5f:solid?9:book?10:7.5f;
            data.FindProperty("impactDamageMultiplier").floatValue=fragile?13:solid?6:book?4:9;
            data.FindProperty("soloDragDamagePerMeter").floatValue=fragile?1.15f:solid?.55f:.8f;
            data.FindProperty("minimumCondition").intValue=condition>0?condition:35;
            data.FindProperty("maximumCondition").intValue=condition>0?condition:100;
        }
    }
}
