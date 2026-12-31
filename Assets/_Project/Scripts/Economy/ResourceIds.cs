namespace TheWarOfLogistic.Economy
{
    public static class ResourceIds
    {
        public const string Timber = "timber";
        public const string Planks = "planks";
        public const string Stone = "stone";
        public const string IronOre = "iron_ore";

        public static string GetDisplayName(string resourceId)
        {
            switch (resourceId)
            {
                case Timber: return "Klady";
                case Planks: return "Prkna";
                case Stone: return "Kamen";
                case IronOre: return "Zelezna ruda";
                default: return resourceId;
            }
        }
    }
}
