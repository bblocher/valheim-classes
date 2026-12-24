namespace ValheimClasses.Catalog
{
    public enum ArmorWeight
    {
        Robes,
        Leather,
        Medium,
        Heavy
    }

    public sealed class GameClass
    {
        public string Id { get; set; }
        public string DisplayName { get; set; }
        public ArmorWeight Armor { get; set; }
        public string PrimaryAttribute { get; set; }
        public string Summary { get; set; }
    }
}
