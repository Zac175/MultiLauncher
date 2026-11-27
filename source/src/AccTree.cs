using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Accessibility;

namespace MultiLauncher
{
    /// <summary>One element in Battle.net's login page, as seen through Windows'
    /// accessibility layer (MSAA/IAccessible). Chromium (which Battle.net is built on)
    /// exposes its web form this way, so we can find the real "Switch account" link and
    /// the email/password fields by role + name instead of guessing pixel positions.</summary>
    internal sealed class AccNode
    {
        public IAccessible Acc;
        public int ChildId;      // 0 = the element itself
        public int Role;
        public string Name = "";
        public string Value = "";
        public int State;
        public int Left, Top, Width, Height;

        public bool Protected { get { return (State & AccTree.STATE_PROTECTED) != 0; } }
        public bool Checked { get { return (State & AccTree.STATE_CHECKED) != 0; } }
        public bool Unavailable { get { return (State & AccTree.STATE_UNAVAILABLE) != 0; } }
        public bool Visible
        {
            get
            {
                return (State & (AccTree.STATE_INVISIBLE | AccTree.STATE_OFFSCREEN)) == 0
                       && Width > 0 && Height > 0;
            }
        }
        public int CenterX { get { return Left + Width / 2; } }
        public int CenterY { get { return Top + Height / 2; } }
        public string RoleName { get { return AccTree.RoleName(Role); } }

        public bool NameHas(string s)
        {
            return Name != null && Name.IndexOf(s, StringComparison.OrdinalIgnoreCase) >= 0;
        }

        /// <summary>Ask the element to take keyboard focus (best-effort supplement to a click).</summary>
        public void TakeFocus()
        {
            try { Acc.accSelect(AccTree.SELFLAG_TAKEFOCUS, ChildId); } catch { }
        }

        public void DoDefaultAction()
        {
            try { Acc.accDoDefaultAction(ChildId); } catch { }
        }
    }

    internal static class AccTree
    {
        [DllImport("oleacc.dll")]
        private static extern int AccessibleObjectFromWindow(IntPtr hwnd, uint id, ref Guid iid,
            [MarshalAs(UnmanagedType.Interface)] out object ppvObject);

        [DllImport("oleacc.dll")]
        private static extern int AccessibleChildren(
            [MarshalAs(UnmanagedType.Interface)] IAccessible paccContainer,
            int iChildStart, int cChildren, [Out] object[] rgvarChildren, out int pcObtained);

        private static Guid IID_IAccessible = new Guid("618736e0-3c3d-11cf-810c-00aa00389b71");
        private const uint OBJID_CLIENT = 0xFFFFFFFC;
        public const int CHILDID_SELF = 0;
        public const int SELFLAG_TAKEFOCUS = 1;

        // MSAA roles we care about
        public const int ROLE_LINK = 0x1E;        // 30
        public const int ROLE_STATICTEXT = 0x29;  // 41
        public const int ROLE_TEXT = 0x2A;        // 42 (editable text field)
        public const int ROLE_PUSHBUTTON = 0x2B;  // 43
        public const int ROLE_CHECKBUTTON = 0x2C; // 44
        public const int ROLE_COMBOBOX = 0x2E;    // 46

        // MSAA states
        public const int STATE_UNAVAILABLE = 0x00000001;
        public const int STATE_FOCUSED = 0x00000004;
        public const int STATE_CHECKED = 0x00000010;
        public const int STATE_INVISIBLE = 0x00008000;
        public const int STATE_OFFSCREEN = 0x00010000;
        public const int STATE_FOCUSABLE = 0x00100000;
        public const int STATE_PROTECTED = 0x20000000;

        public static string RoleName(int r)
        {
            switch (r)
            {
                case ROLE_LINK: return "link";
                case ROLE_STATICTEXT: return "text";
                case ROLE_TEXT: return "edit";
                case ROLE_PUSHBUTTON: return "button";
                case ROLE_CHECKBUTTON: return "checkbox";
                case ROLE_COMBOBOX: return "combo";
                default: return "role#" + r;
            }
        }

        private static IAccessible FromWindow(IntPtr hwnd)
        {
            object obj;
            Guid iid = IID_IAccessible;
            try
            {
                int hr = AccessibleObjectFromWindow(hwnd, OBJID_CLIENT, ref iid, out obj);
                if (hr != 0 || obj == null) return null;
                return obj as IAccessible;
            }
            catch { return null; }
        }

        /// <summary>Collect every accessible element under a window and its Chromium child
        /// windows. Querying like this is also what nudges Chromium into exposing its tree.
        /// Duplicates (the same content reachable via several root windows) are removed.</summary>
        public static List<AccNode> Collect(IntPtr mainHwnd)
        {
            var nodes = new List<AccNode>();
            var roots = new List<IntPtr> { mainHwnd };
            roots.AddRange(Native.GetDescendantWindows(mainHwnd));
            var seenWin = new HashSet<IntPtr>();
            foreach (var h in roots)
            {
                if (h == IntPtr.Zero || !seenWin.Add(h)) continue;
                var root = FromWindow(h);
                if (root == null) continue;
                try { Walk(root, CHILDID_SELF, 0, nodes); } catch { }
            }
            // de-duplicate by role + name + rectangle
            var uniq = new List<AccNode>();
            var keys = new HashSet<string>();
            foreach (var n in nodes)
            {
                string key = n.Role + "|" + n.Name + "|" + n.Left + "|" + n.Top + "|" + n.Width + "|" + n.Height;
                if (keys.Add(key)) uniq.Add(n);
            }
            return uniq;
        }

        private static void Walk(IAccessible acc, int childId, int depth, List<AccNode> outNodes)
        {
            if (acc == null || depth > 48 || outNodes.Count > 5000) return;

            AccNode node = Describe(acc, childId);
            if (node != null) outNodes.Add(node);

            // Simple (child-id) elements have no children of their own.
            if (childId != CHILDID_SELF) return;

            int count;
            try { count = acc.accChildCount; } catch { return; }
            if (count <= 0 || count > 5000) return;

            object[] kids = new object[count];
            int got;
            try { if (AccessibleChildren(acc, 0, count, kids, out got) != 0) return; }
            catch { return; }

            for (int i = 0; i < got && i < kids.Length; i++)
            {
                object k = kids[i];
                var sub = k as IAccessible;
                if (sub != null) Walk(sub, CHILDID_SELF, depth + 1, outNodes);
                else if (k is int)
                {
                    AccNode leaf = Describe(acc, (int)k);
                    if (leaf != null) outNodes.Add(leaf);
                }
            }
        }

        private static AccNode Describe(IAccessible acc, int childId)
        {
            object idv = childId;
            int role = -1, state = 0, l = 0, t = 0, w = 0, h = 0;
            string name = "", val = "";
            try { object ro = acc.get_accRole(idv); if (ro is int) role = (int)ro; } catch { }
            try { object so = acc.get_accState(idv); if (so is int) state = (int)so; } catch { }
            try { name = acc.get_accName(idv) ?? ""; } catch { }
            try { val = acc.get_accValue(idv) ?? ""; } catch { }
            try { acc.accLocation(out l, out t, out w, out h, idv); } catch { }
            return new AccNode
            {
                Acc = acc, ChildId = childId, Role = role, Name = name, Value = val,
                State = state, Left = l, Top = t, Width = w, Height = h
            };
        }

        // ---- finders -------------------------------------------------------

        /// <summary>The password box: an editable field that is protected (masked) or named
        /// like a password.</summary>
        public static AccNode FindPassword(List<AccNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (!n.Visible || n.Unavailable) continue;
                if (n.Role != ROLE_TEXT && n.Role != ROLE_COMBOBOX) continue;
                if (n.Protected || n.NameHas("password")) return n;
            }
            return null;
        }

        /// <summary>The email / account-name box on an email-entry page. Deliberately strict
        /// so it can't match a stray unnamed edit box: it must either be labelled like an
        /// email/account field, or be a normal-width input (not a tiny hidden one).</summary>
        public static AccNode FindEmailInput(List<AccNode> nodes)
        {
            AccNode wideFallback = null;
            foreach (var n in nodes)
            {
                if (!n.Visible || n.Unavailable) continue;
                if (n.Role != ROLE_TEXT && n.Role != ROLE_COMBOBOX) continue;
                if (n.Protected || n.NameHas("password")) continue;
                bool named = n.NameHas("email") || n.NameHas("e-mail") || n.NameHas("account")
                          || n.NameHas("phone") || n.NameHas("user") || n.NameHas("battletag")
                          || n.NameHas("tag") || n.NameHas("login");
                if (named) return n;
                if (n.Width >= 250 && wideFallback == null) wideFallback = n;
            }
            return wideFallback;
        }

        /// <summary>First visible node of one of the given roles whose name contains any
        /// of the given substrings.</summary>
        public static AccNode FindByName(List<AccNode> nodes, string[] names, int[] roles)
        {
            foreach (var n in nodes)
            {
                if (!n.Visible) continue;
                bool roleOk = false;
                foreach (var r in roles) if (n.Role == r) { roleOk = true; break; }
                if (!roleOk) continue;
                foreach (var s in names) if (n.NameHas(s)) return n;
            }
            return null;
        }

        /// <summary>A static text that looks like an email address (the account a
        /// "Welcome back" screen is showing).</summary>
        public static AccNode FindEmailText(List<AccNode> nodes)
        {
            foreach (var n in nodes)
            {
                if (!n.Visible) continue;
                if (n.Role != ROLE_STATICTEXT) continue;
                string s = (n.Name ?? "").Trim();   // Battle.net pads it with a trailing space
                if (s.IndexOf('@') > 0 && s.IndexOf('.') > 0 && s.Length < 120 && s.IndexOf(' ') < 0)
                    return n;
            }
            return null;
        }
    }
}
