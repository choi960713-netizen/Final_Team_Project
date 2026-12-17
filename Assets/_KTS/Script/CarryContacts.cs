using UnityEngine;

namespace KTS
{
    // 소형·중형 프리팹의 FBX 삼각형에서 추출한 로컬 접촉점과 바깥쪽 법선.
    internal static class CarryContacts
    {
        internal readonly struct Contact
        {
            public readonly Vector3 point, normal;

            public Contact(Vector3 point, Vector3 normal)
            {
                this.point = point;
                this.normal = normal;
            }
        }

        internal static bool TryGet(string itemName, out Contact left, out Contact right)
        {
            switch (itemName)
            {
                case "AntiqueBarberChair":
                    left = new Contact(new Vector3(-0.346772f, -0.042500f, -0.177340f), new Vector3(-0.993712f, -0.000000f, 0.111964f));
                    right = new Contact(new Vector3(0.315991f, -0.042500f, -0.177340f), new Vector3(0.993712f, -0.000000f, 0.111965f));
                    return true;
                case "BrassVase_Tall":
                    left = new Contact(new Vector3(-0.105477f, 0.000000f, -0.030376f), new Vector3(-0.957291f, -0.161967f, -0.239500f));
                    right = new Contact(new Vector3(0.105477f, 0.000000f, -0.030376f), new Vector3(0.957291f, -0.161967f, -0.239500f));
                    return true;
                case "Bust_MarbleRenaissance":
                    left = new Contact(new Vector3(-0.110059f, -0.059862f, -0.029018f), new Vector3(-0.689817f, -0.083496f, -0.719153f));
                    right = new Contact(new Vector3(0.134786f, -0.104759f, -0.061635f), new Vector3(0.999716f, -0.009879f, -0.021705f));
                    return true;
                case "CarvedStool":
                    left = new Contact(new Vector3(-0.260569f, -0.036651f, -0.189330f), new Vector3(-0.994091f, -0.002059f, -0.108533f));
                    right = new Contact(new Vector3(0.261122f, -0.036651f, -0.177160f), new Vector3(0.979869f, 0.000571f, 0.199641f));
                    return true;
                case "Chair_GothicThrone":
                    left = new Contact(new Vector3(-0.287842f, -0.063750f, -0.167981f), new Vector3(-0.999998f, -0.002125f, -0.000112f));
                    right = new Contact(new Vector3(0.286769f, -0.063750f, -0.167981f), new Vector3(0.999998f, -0.002127f, -0.000111f));
                    return true;
                case "Chair_WingbackArmchair":
                    left = new Contact(new Vector3(-0.252410f, -0.042500f, -0.196447f), new Vector3(-0.990770f, 0.029040f, -0.132403f));
                    right = new Contact(new Vector3(0.247268f, -0.021250f, -0.216462f), new Vector3(0.980555f, -0.004814f, -0.196183f));
                    return true;
                case "DiningChair":
                    left = new Contact(new Vector3(-0.187795f, -0.042500f, -0.146243f), new Vector3(-0.844950f, -0.013159f, -0.534684f));
                    right = new Contact(new Vector3(0.187821f, -0.042500f, -0.146243f), new Vector3(0.840330f, -0.015677f, -0.541849f));
                    return true;
                case "Dresser_Tallboy":
                    left = new Contact(new Vector3(-0.227085f, -0.042500f, -0.244042f), new Vector3(0.000000f, 0.000000f, -1.000000f));
                    right = new Contact(new Vector3(0.227085f, -0.042500f, -0.244042f), new Vector3(0.000000f, 0.000000f, -1.000000f));
                    return true;
                case "Dresser_WideVanity":
                    left = new Contact(new Vector3(-0.218900f, -0.042500f, -0.494451f), new Vector3(0.000001f, -0.000000f, -1.000000f));
                    right = new Contact(new Vector3(0.218900f, -0.042500f, -0.494450f), new Vector3(0.000001f, -0.000000f, -1.000000f));
                    return true;
                case "DressingMirror":
                    left = new Contact(new Vector3(-0.243238f, -0.042500f, -0.010329f), new Vector3(-1.000000f, -0.000045f, -0.000000f));
                    right = new Contact(new Vector3(0.243238f, -0.042500f, -0.010329f), new Vector3(1.000000f, -0.000045f, -0.000000f));
                    return true;
                case "FancyPictureFrame_M":
                    left = new Contact(new Vector3(-0.301397f, -0.040466f, -0.009397f), new Vector3(-1.000000f, 0.000635f, -0.000000f));
                    right = new Contact(new Vector3(0.301397f, -0.040466f, -0.009397f), new Vector3(1.000000f, 0.000635f, 0.000000f));
                    return true;
                case "FramedPortrait":
                    left = new Contact(new Vector3(-0.323473f, -0.042500f, -0.031151f), new Vector3(-0.991104f, 0.000308f, 0.133089f));
                    right = new Contact(new Vector3(0.319605f, -0.042500f, -0.033291f), new Vector3(0.999966f, -0.000035f, 0.008236f));
                    return true;
                case "HallwayConsole":
                    left = new Contact(new Vector3(-0.218933f, 0.249637f, -0.148580f), new Vector3(0.000000f, 0.000000f, -1.000000f));
                    right = new Contact(new Vector3(0.218933f, 0.249637f, -0.148580f), new Vector3(0.000000f, -0.000000f, -1.000000f));
                    return true;
                case "Nightstand":
                    left = new Contact(new Vector3(-0.221745f, -0.035777f, -0.190194f), new Vector3(-1.000000f, 0.000000f, -0.000000f));
                    right = new Contact(new Vector3(0.219486f, -0.035777f, -0.190194f), new Vector3(1.000000f, -0.000000f, -0.000000f));
                    return true;
                case "PottedPlant_Bushy":
                    left = new Contact(new Vector3(-0.231284f, -0.127500f, 0.001967f), new Vector3(-0.900700f, -0.007665f, -0.434373f));
                    right = new Contact(new Vector3(0.246655f, -0.042500f, -0.056082f), new Vector3(0.962552f, -0.100648f, -0.251720f));
                    return true;
                case "PottedPlant_Tall":
                    left = new Contact(new Vector3(-0.223057f, -0.170000f, -0.084078f), new Vector3(-0.782407f, -0.039145f, -0.621536f));
                    right = new Contact(new Vector3(0.105913f, -0.021250f, -0.090027f), new Vector3(0.893726f, -0.064364f, -0.443972f));
                    return true;
                case "Statue_BronzeBull":
                    left = new Contact(new Vector3(-0.070684f, -0.025169f, -0.064482f), new Vector3(-0.996597f, -0.020729f, -0.079777f));
                    right = new Contact(new Vector3(0.083313f, -0.025169f, -0.077976f), new Vector3(0.997372f, 0.000384f, -0.072445f));
                    return true;
                case "Statue_BronzeHorse":
                    left = new Contact(new Vector3(-0.107463f, -0.158182f, -0.084768f), new Vector3(-1.000000f, -0.000000f, 0.000000f));
                    right = new Contact(new Vector3(0.107463f, -0.158182f, -0.084768f), new Vector3(1.000000f, -0.000000f, -0.000000f));
                    return true;
                case "Statue_CarvedLion":
                    left = new Contact(new Vector3(-0.129952f, -0.025370f, 0.002195f), new Vector3(-0.990399f, -0.019542f, 0.136850f));
                    right = new Contact(new Vector3(0.158978f, -0.012685f, 0.002195f), new Vector3(0.990405f, -0.006669f, -0.138036f));
                    return true;
                case "TeaTable":
                    left = new Contact(new Vector3(-0.174565f, -0.042500f, -0.163730f), new Vector3(-1.000000f, -0.000000f, -0.000000f));
                    right = new Contact(new Vector3(0.174565f, -0.042500f, -0.163730f), new Vector3(1.000000f, 0.000000f, -0.000000f));
                    return true;
                case "TravelTrunk":
                    left = new Contact(new Vector3(-0.225852f, -0.035967f, -0.254036f), new Vector3(-0.025065f, 0.003840f, -0.999678f));
                    right = new Contact(new Vector3(0.225852f, -0.035967f, -0.254032f), new Vector3(-0.004816f, 0.000388f, -0.999988f));
                    return true;
                case "VelvetArmchair":
                    left = new Contact(new Vector3(-0.225102f, -0.042500f, -0.332084f), new Vector3(-0.305269f, -0.028830f, -0.951830f));
                    right = new Contact(new Vector3(0.225102f, -0.042500f, -0.332084f), new Vector3(0.305269f, -0.028830f, -0.951830f));
                    return true;
                case "VictorianCoffeeTable":
                    left = new Contact(new Vector3(-0.229787f, -0.030413f, -0.465229f), new Vector3(0.000000f, 0.043775f, -0.999041f));
                    right = new Contact(new Vector3(0.229787f, -0.030413f, -0.465229f), new Vector3(0.000000f, 0.043775f, -0.999041f));
                    return true;
                case "VintageSchoolChair":
                    left = new Contact(new Vector3(-0.242471f, 0.000000f, -0.122635f), new Vector3(-0.999908f, 0.013560f, 0.000114f));
                    right = new Contact(new Vector3(0.242471f, 0.000000f, -0.122635f), new Vector3(0.999908f, 0.013556f, 0.000114f));
                    return true;
                case "VintageSchoolDesk":
                    left = new Contact(new Vector3(-0.355080f, -0.042500f, -0.217242f), new Vector3(-1.000000f, -0.000000f, -0.000000f));
                    right = new Contact(new Vector3(0.355080f, -0.042500f, -0.217242f), new Vector3(1.000000f, 0.000000f, 0.000000f));
                    return true;
                case "VintageSuitcase":
                    left = new Contact(new Vector3(-0.218124f, -0.033015f, -0.114793f), new Vector3(0.005855f, -0.000001f, -0.999983f));
                    right = new Contact(new Vector3(0.218124f, -0.033015f, -0.114793f), new Vector3(-0.005856f, 0.000000f, -0.999983f));
                    return true;
                case "WoodBarrel":
                    left = new Contact(new Vector3(-0.233699f, -0.042500f, -0.295368f), new Vector3(-0.709049f, -0.043164f, -0.703837f));
                    right = new Contact(new Vector3(0.244828f, -0.042500f, -0.283948f), new Vector3(0.704125f, -0.042616f, -0.708796f));
                    return true;
                case "WoodenCrate":
                    left = new Contact(new Vector3(-0.348328f, -0.040643f, -0.103756f), new Vector3(-1.000000f, -0.000000f, -0.000000f));
                    right = new Contact(new Vector3(0.348328f, -0.040643f, -0.103756f), new Vector3(1.000000f, 0.000000f, -0.000000f));
                    return true;
                case "WritingDesk":
                    left = new Contact(new Vector3(-0.228343f, -0.042500f, -0.243407f), new Vector3(-0.000000f, -0.000000f, -1.000000f));
                    right = new Contact(new Vector3(0.228343f, -0.042500f, -0.243407f), new Vector3(-0.000000f, -0.000000f, -1.000000f));
                    return true;
                case "AntiqueBinoculars":
                    left = new Contact(new Vector3(-0.086478f, -0.003984f, -0.021820f), new Vector3(-0.995806f, 0.007499f, -0.091182f));
                    right = new Contact(new Vector3(0.086481f, -0.003984f, -0.021820f), new Vector3(0.996036f, 0.007547f, -0.088633f));
                    return true;
                case "AntiqueBottle":
                    left = new Contact(new Vector3(-0.142026f, -0.048160f, -0.020324f), new Vector3(-0.792987f, 0.001372f, -0.609237f));
                    right = new Contact(new Vector3(0.333712f, -0.038528f, -0.016556f), new Vector3(0.923632f, 0.001386f, -0.383279f));
                    return true;
                case "AntiqueMetalJug":
                    left = new Contact(new Vector3(-0.092692f, -0.033428f, -0.026103f), new Vector3(-0.974928f, -0.000000f, -0.222520f));
                    right = new Contact(new Vector3(0.096174f, -0.033428f, -0.012011f), new Vector3(0.995591f, -0.008603f, -0.093402f));
                    return true;
                case "AntiqueTelephoneClock":
                    left = new Contact(new Vector3(-0.142175f, -0.029134f, -0.048855f), new Vector3(-1.000000f, -0.000000f, 0.000000f));
                    right = new Contact(new Vector3(0.132967f, -0.029134f, -0.048855f), new Vector3(1.000000f, -0.000000f, 0.000000f));
                    return true;
                case "BrassGoblet":
                    left = new Contact(new Vector3(-0.161593f, -0.071505f, -0.075508f), new Vector3(-0.995184f, 0.000000f, -0.098022f));
                    right = new Contact(new Vector3(0.182370f, 0.000000f, -0.075508f), new Vector3(0.990212f, 0.014504f, 0.138818f));
                    return true;
                case "CeramicJug":
                    left = new Contact(new Vector3(-0.092512f, -0.006141f, -0.030425f), new Vector3(-0.946802f, -0.008040f, -0.321717f));
                    right = new Contact(new Vector3(0.137379f, 0.006141f, -0.002243f), new Vector3(0.997181f, 0.020531f, -0.072171f));
                    return true;
                case "CeramicUrn":
                    left = new Contact(new Vector3(-0.118572f, -0.012775f, -0.046317f), new Vector3(-0.946886f, -0.005354f, -0.321524f));
                    right = new Contact(new Vector3(0.118572f, -0.012775f, -0.046317f), new Vector3(0.946886f, -0.005353f, -0.321524f));
                    return true;
                case "CeramicVase_Round":
                    left = new Contact(new Vector3(-0.102774f, -0.017971f, -0.023916f), new Vector3(-0.979694f, -0.089105f, -0.179611f));
                    right = new Contact(new Vector3(0.102774f, -0.017971f, -0.023916f), new Vector3(0.979694f, -0.089104f, -0.179611f));
                    return true;
                case "OilLamp_Victorian":
                    left = new Contact(new Vector3(-0.032229f, -0.051308f, -0.012986f), new Vector3(-0.954991f, 0.058050f, -0.290899f));
                    right = new Contact(new Vector3(0.032218f, -0.051308f, -0.012986f), new Vector3(0.953000f, 0.055266f, -0.297888f));
                    return true;
                case "PorcelainHorse":
                    left = new Contact(new Vector3(-0.064243f, -0.025576f, -0.006624f), new Vector3(-0.923218f, 0.014458f, -0.384005f));
                    right = new Contact(new Vector3(0.054634f, -0.102305f, -0.009214f), new Vector3(0.994130f, -0.000000f, -0.108193f));
                    return true;
                case "SilverTeapotSet":
                    left = new Contact(new Vector3(-0.138366f, -0.028788f, 0.026800f), new Vector3(-0.968810f, -0.035642f, -0.245230f));
                    right = new Contact(new Vector3(0.200660f, -0.067172f, -0.184769f), new Vector3(0.896621f, -0.059885f, -0.438730f));
                    return true;
                case "StoneCatStatue":
                    left = new Contact(new Vector3(-0.071132f, -0.074025f, -0.037489f), new Vector3(-0.941945f, 0.042347f, -0.333085f));
                    right = new Contact(new Vector3(0.075504f, -0.098700f, -0.027379f), new Vector3(0.998549f, 0.006092f, 0.053505f));
                    return true;
                case "TableCandle":
                    left = new Contact(new Vector3(-0.018593f, -0.019152f, -0.006064f), new Vector3(-0.952198f, -0.009938f, -0.305320f));
                    right = new Contact(new Vector3(0.018507f, -0.019152f, -0.006064f), new Vector3(0.953436f, -0.012514f, -0.301336f));
                    return true;
                case "WallClock":
                    left = new Contact(new Vector3(-0.163609f, -0.060625f, -0.032010f), new Vector3(-0.999965f, -0.008425f, -0.000024f));
                    right = new Contact(new Vector3(0.163609f, -0.060625f, -0.032010f), new Vector3(0.999965f, -0.008425f, -0.000024f));
                    return true;
                case "WoodenLantern":
                    left = new Contact(new Vector3(-0.089333f, -0.030814f, -0.059552f), new Vector3(-0.999987f, -0.000000f, -0.005018f));
                    right = new Contact(new Vector3(0.087386f, -0.030814f, -0.059552f), new Vector3(0.999993f, -0.000000f, -0.003763f));
                    return true;
                default:
                    left = right = default;
                    return false;
            }
        }
    }
}
