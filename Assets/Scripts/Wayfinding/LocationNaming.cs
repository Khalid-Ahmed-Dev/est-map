using System;
using UnityEngine;

namespace ESTMap.Wayfinding
{
    public enum NavLocationKind
    {
        Salle,
        Classe,
        Service,
        Admin,
        Security,
        Other
    }

    /// <summary>Noms et couleurs pour distinguer salles, classes, services...</summary>
    public static class LocationNaming
    {
        public static NavLocationKind InferKind(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return NavLocationKind.Other;

            string n = displayName.Trim().ToLowerInvariant();
            if (n.Contains("security") || n.Contains("securite"))
                return NavLocationKind.Security;
            if (n.StartsWith("salle") || n.Contains(" salle "))
                return NavLocationKind.Salle;
            if (n.Contains("class") || n.Contains("classe"))
                return NavLocationKind.Classe;
            if (n.Contains("admin") || n.Contains("direction") || n.Contains("bureau"))
                return NavLocationKind.Admin;
            if (n.Contains("cafet") || n.Contains("service") || n.Contains("resto") ||
                n.Contains("toilet") || n.Contains("wc") || n.Contains("sanit"))
                return NavLocationKind.Service;
            return NavLocationKind.Other;
        }

        public static Color ColorForKind(NavLocationKind kind)
        {
            switch (kind)
            {
                case NavLocationKind.Salle: return new Color(0.25f, 0.55f, 0.95f);
                case NavLocationKind.Classe: return new Color(0.2f, 0.78f, 0.35f);
                case NavLocationKind.Service: return new Color(0.95f, 0.62f, 0.15f);
                case NavLocationKind.Admin: return new Color(0.72f, 0.35f, 0.85f);
                case NavLocationKind.Security: return new Color(0.92f, 0.28f, 0.28f);
                default: return new Color(0.85f, 0.85f, 0.85f);
            }
        }

        public static string KindPrefix(NavLocationKind kind)
        {
            switch (kind)
            {
                case NavLocationKind.Salle: return "Salle";
                case NavLocationKind.Classe: return "Classe";
                case NavLocationKind.Service: return "Service";
                case NavLocationKind.Admin: return "Admin";
                case NavLocationKind.Security: return "Security";
                default: return "Lieu";
            }
        }

        public static string MenuLabel(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return "Lieu";
            var kind = InferKind(displayName);
            return $"[{KindPrefix(kind)}] {displayName}";
        }

        public static string WorldLabel(string displayName)
        {
            if (string.IsNullOrWhiteSpace(displayName))
                return "?";

            var kind = InferKind(displayName);
            string n = displayName.Trim();

            if (kind == NavLocationKind.Salle)
            {
                int i = n.ToLowerInvariant().IndexOf("salle", StringComparison.Ordinal);
                if (i >= 0)
                {
                    string rest = n.Substring(i + 5).Trim();
                    if (!string.IsNullOrEmpty(rest))
                        return "Salle\n" + rest;
                }
            }

            if (kind == NavLocationKind.Classe)
                return "Classe\n" + StripKindWord(n, "classe", "class");

            return displayName;
        }

        public static int KindSortOrder(NavLocationKind kind)
        {
            switch (kind)
            {
                case NavLocationKind.Salle: return 0;
                case NavLocationKind.Classe: return 1;
                case NavLocationKind.Service: return 2;
                case NavLocationKind.Admin: return 3;
                case NavLocationKind.Security: return 4;
                default: return 5;
            }
        }

        public static string ResolveMenuSelection(string menuText)
        {
            if (string.IsNullOrWhiteSpace(menuText))
                return menuText;

            int close = menuText.IndexOf(']');
            if (menuText.StartsWith("[") && close > 1 && close < menuText.Length - 1)
                return menuText.Substring(close + 1).Trim();

            return menuText.Trim();
        }

        static string StripKindWord(string text, params string[] words)
        {
            string t = text;
            foreach (string w in words)
            {
                int i = t.ToLowerInvariant().IndexOf(w, StringComparison.Ordinal);
                if (i >= 0)
                    t = t.Remove(i, w.Length);
            }
            return t.Trim(' ', '-', ':');
        }
    }
}
