using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using ValheimClasses.Catalog;

namespace ValheimClasses.Gameplay
{
    /// <summary>
    /// Marks a public static method as the cast handler for one skill op.
    /// The method signature is bool Handler(Player player, SkillDef skill).
    /// Return true when the skill landed and should spend its cost. Return false when it failed and should spend nothing.
    /// </summary>
    [AttributeUsage(AttributeTargets.Method, AllowMultiple = false)]
    public sealed class ClassCastAttribute : Attribute
    {
        /// <summary>
        /// Creates a cast mark for one catalog op.
        /// </summary>
        /// <param name="op">The skill op string, such as warline. It must not match an op the shared skill switch already handles.</param>
        public ClassCastAttribute(string op)
        {
            Op = op;
        }

        /// <summary>
        /// The skill op string this method handles.
        /// </summary>
        public string Op { get; private set; }
    }

    /// <summary>
    /// Finds class-owned cast handlers so a new class does not have to edit the shared skill switch.
    /// </summary>
    public static class ClassHooks
    {
        private static Dictionary<string, MethodInfo> handlers;
        private static bool scanned;

        /// <summary>
        /// Runs the handler registered for this skill's op.
        /// </summary>
        /// <param name="player">The caster. Null does nothing.</param>
        /// <param name="skill">The skill being cast. Null does nothing.</param>
        /// <returns>True when a handler ran and the skill should spend its cost.</returns>
        public static bool TryCast(Player player, SkillDef skill)
        {
            if (player == null || skill == null || string.IsNullOrEmpty(skill.Op))
            {
                return false;
            }

            Ensure();
            MethodInfo method;
            if (handlers == null || !handlers.TryGetValue(skill.Op, out method))
            {
                return false;
            }

            object result = method.Invoke(null, new object[] { player, skill });
            return result is bool && (bool)result;
        }

        /// <summary>
        /// True when a class file owns this skill's op.
        /// </summary>
        /// <param name="skill">The skill being cast. Null is not owned.</param>
        /// <returns>True when a handler is registered for the op.</returns>
        public static bool Has(SkillDef skill)
        {
            if (skill == null || string.IsNullOrEmpty(skill.Op))
            {
                return false;
            }

            Ensure();
            return handlers != null && handlers.ContainsKey(skill.Op);
        }

        private static void Ensure()
        {
            if (scanned)
            {
                return;
            }

            scanned = true;
            handlers = new Dictionary<string, MethodInfo>();
            Type[] types = LoadTypes();
            for (int i = 0; i < types.Length; i++)
            {
                Type type = types[i];
                if (type == null)
                {
                    continue;
                }

                MethodInfo[] methods = type.GetMethods(BindingFlags.Public | BindingFlags.Static);
                for (int m = 0; m < methods.Length; m++)
                {
                    object[] marks = methods[m].GetCustomAttributes(typeof(ClassCastAttribute), false);
                    if (marks == null || marks.Length == 0)
                    {
                        continue;
                    }

                    ClassCastAttribute mark = marks[0] as ClassCastAttribute;
                    if (mark == null || string.IsNullOrEmpty(mark.Op) || handlers.ContainsKey(mark.Op))
                    {
                        continue;
                    }

                    ParameterInfo[] parameters = methods[m].GetParameters();
                    if (methods[m].ReturnType != typeof(bool) || parameters.Length != 2)
                    {
                        continue;
                    }

                    handlers.Add(mark.Op, methods[m]);
                }
            }
        }

        private static Type[] LoadTypes()
        {
            try
            {
                return typeof(ClassHooks).Assembly.GetTypes();
            }
            catch (ReflectionTypeLoadException ex)
            {
                return ex.Types ?? new Type[0];
            }
        }
    }
}
