using System;
using System.Collections.Generic;
using System.Text.RegularExpressions;

namespace MultiLauncher
{
    /// <summary>
    /// Keeps account names out of anything that is written down. Every log line goes
    /// through <see cref="Scrub"/> before it reaches the file or the progress window, so
    /// an email, a phone-number login or a BattleTag can't end up on disk even when it is
    /// part of a page element's name or an error message from Windows.
    /// </summary>
    internal static class Redact
    {
        public const string EmailMark = "<email>";
        public const string AccountMark = "<account>";
        public const string TagMark = "<battletag>";

        private static readonly Regex EmailRx = new Regex(
            @"[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(?:\.[A-Za-z0-9\-]+)+",
            RegexOptions.Compiled);

        // Name#1234 (BattleTags end in four or more digits).
        private static readonly Regex TagRx = new Regex(
            @"[^\s""'\[\]()<>,;:]{2,}#\d{4,}",
            RegexOptions.Compiled);

        private static readonly object Gate = new object();
        private static readonly List<string> Known = new List<string>();

        /// <summary>Register a login name (email, phone number, ...) so it is removed from
        /// log lines even when it doesn't look like an email.</summary>
        public static void Remember(string name)
        {
            if (name == null) return;
            name = name.Trim();
            if (name.Length < 3) return;
            lock (Gate)
            {
                foreach (var k in Known)
                    if (string.Equals(k, name, StringComparison.OrdinalIgnoreCase)) return;
                Known.Add(name);
                // Longest first, so one name that contains another is replaced whole.
                Known.Sort((a, b) => b.Length.CompareTo(a.Length));
            }
        }

        public static void Forget()
        {
            lock (Gate) Known.Clear();
        }

        /// <summary>Remove account names from a line of text.</summary>
        public static string Scrub(string s)
        {
            if (string.IsNullOrEmpty(s)) return s;
            string[] known;
            lock (Gate) known = Known.ToArray();
            foreach (var k in known) s = ReplaceIgnoreCase(s, k, AccountMark);
            if (s.IndexOf('@') >= 0) s = EmailRx.Replace(s, EmailMark);
            if (s.IndexOf('#') >= 0) s = TagRx.Replace(s, TagMark);
            return s;
        }

        private static string ReplaceIgnoreCase(string s, string find, string with)
        {
            int at = s.IndexOf(find, StringComparison.OrdinalIgnoreCase);
            if (at < 0) return s;
            var sb = new System.Text.StringBuilder(s.Length);
            int from = 0;
            while (at >= 0)
            {
                sb.Append(s, from, at - from).Append(with);
                from = at + find.Length;
                at = s.IndexOf(find, from, StringComparison.OrdinalIgnoreCase);
            }
            sb.Append(s, from, s.Length - from);
            return sb.ToString();
        }

        /// <summary>A login name shortened for showing on screen: "j***@g***.com".</summary>
        public static string Mask(string name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            int at = name.IndexOf('@');
            if (at <= 0 || at == name.Length - 1)
                return name.Substring(0, Math.Min(2, name.Length)) + "***";
            string domain = name.Substring(at + 1);
            int dot = domain.LastIndexOf('.');
            string tail = dot > 0 ? domain.Substring(dot) : string.Empty;
            return name.Substring(0, 1) + "***@" + domain.Substring(0, 1) + "***" + tail;
        }
    }
}
