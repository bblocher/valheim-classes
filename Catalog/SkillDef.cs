namespace ValheimClasses.Catalog
{
    public sealed class SkillDef
    {
        public string ClassId { get; set; }
        public int Level { get; set; }
        public string Id { get; set; }
        public string Name { get; set; }
        public string Kind { get; set; }
        public string Text { get; set; }
        public string Button { get; set; }
        public bool OnBar { get; set; }
        public string Op { get; set; }
        public float A { get; set; }
        public float B { get; set; }
        public float C { get; set; }
        public string Arg { get; set; }

        /// <summary>
        /// Fixed eitr cost from the optional last catalog column, or 0 to use the cost formula.
        /// </summary>
        public float Eitr { get; set; }
    }
}
