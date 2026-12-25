using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;

namespace ValheimClasses.Catalog
{
    public static class SkillCatalog
    {
        private static readonly List<SkillDef> skills = new List<SkillDef>();

        static SkillCatalog()
        {
            Load("ValheimClasses.Catalog.skills_a.txt");
            Load("ValheimClasses.Catalog.skills_b.txt");
        }

        public static IReadOnlyList<SkillDef> All
        {
            get { return skills; }
        }

        /// <summary>
        /// The skill row with this id, or null when the id is not in the catalog.
        /// </summary>
        /// <param name="id">Catalog id, such as shaman.20.haste.</param>
        /// <returns>The matching skill, or null.</returns>
        public static SkillDef Find(string id)
        {
            if (string.IsNullOrEmpty(id))
            {
                return null;
            }

            for (int i = 0; i < skills.Count; i++)
            {
                if (skills[i].Id == id)
                {
                    return skills[i];
                }
            }

            return null;
        }

        public static List<SkillDef> ForClass(string classId)
        {
            List<SkillDef> list = new List<SkillDef>();
            for (int i = 0; i < skills.Count; i++)
            {
                if (skills[i].ClassId == classId)
                {
                    list.Add(skills[i]);
                }
            }

            return list;
        }

        private static void Load(string resourceName)
        {
            Assembly asm = typeof(SkillCatalog).Assembly;
            Stream stream = asm.GetManifestResourceStream(resourceName);
            if (stream == null)
            {
                return;
            }

            using (stream)
            using (StreamReader reader = new StreamReader(stream))
            {
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    if (line.Length == 0 || line[0] == '#')
                    {
                        continue;
                    }

                    string[] parts = line.Split('|');
                    if (parts.Length < 12)
                    {
                        continue;
                    }

                    skills.Add(new SkillDef
                    {
                        ClassId = parts[0],
                        Level = int.Parse(parts[1], CultureInfo.InvariantCulture),
                        Name = parts[2],
                        Kind = parts[3],
                        Text = parts[4],
                        Button = parts[5],
                        Op = parts[6],
                        A = Parse(parts[7]),
                        B = Parse(parts[8]),
                        C = Parse(parts[9]),
                        Arg = parts[10] == "-" ? string.Empty : parts[10],
                        OnBar = parts[11] == "1",
                        Eitr = parts.Length > 12 ? Parse(parts[12]) : 0f,
                        Id = parts[0] + "." + parts[1] + "." + parts[5]
                    });
                }
            }
        }

        private static float Parse(string raw)
        {
            float value;
            if (float.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
            {
                return value;
            }

            return 0f;
        }
    }
}
