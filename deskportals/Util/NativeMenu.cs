using System.Runtime.InteropServices;

namespace DeskPortals.Util
{
    /// <summary>
    /// A Win32 popup menu, so the frame's title-bar menu looks like Explorer's (decision 2026-11-18).
    /// Items run their action after the menu closes. Dispose destroys the menu and its submenus.
    /// </summary>
    internal sealed class NativeMenu : IDisposable
    {
        private const uint MF_STRING = 0x0000, MF_GRAYED = 0x0001, MF_CHECKED = 0x0008, MF_POPUP = 0x0010, MF_SEPARATOR = 0x0800;
        private const uint MF_BYCOMMAND = 0x0000, MF_BYPOSITION = 0x0400;
        private const uint TPM_RIGHTBUTTON = 0x0002, TPM_RETURNCMD = 0x0100;

        private readonly IntPtr _handle;
        private readonly List<Action> _actions; // shared with submenus; command id = _idBase + index + 1
        private readonly uint _idBase;
        private readonly bool _isRoot;
        private readonly bool _insertAtTop; // items go before an existing menu's items (the shell's)
        private uint _insertPosition;

        public NativeMenu() : this(0)
        {
        }

        /// <summary>A menu whose command ids start after idBase, so it can share a menu with other items (the shell's).</summary>
        public NativeMenu(uint idBase)
        {
            _handle = CreatePopupMenu();
            _actions = new List<Action>();
            _idBase = idBase;
            _isRoot = true;
        }

        /// <summary>Adds items at the top of an existing menu; the caller owns and destroys that menu.</summary>
        public NativeMenu(IntPtr existingMenu, uint idBase)
        {
            _handle = existingMenu;
            _actions = new List<Action>();
            _idBase = idBase;
            _insertAtTop = true;
        }

        private NativeMenu(List<Action> actions, uint idBase)
        {
            _handle = CreatePopupMenu();
            _actions = actions;
            _idBase = idBase;
        }

        /// <summary>Runs the item with this command id if it is one of this menu's; returns false otherwise.</summary>
        public bool TryRun(uint id)
        {
            if (id <= _idBase || id > _idBase + (uint)_actions.Count) return false;
            _actions[(int)(id - _idBase) - 1]();
            return true;
        }

        /// <summary>Adds an item. A null action makes a disabled, information-only item.</summary>
        public void Add(string text, Action? onClick, bool isChecked = false)
        {
            uint id = 0;
            if (onClick != null)
            {
                _actions.Add(onClick);
                id = _idBase + (uint)_actions.Count;
            }
            uint flags = MF_STRING | (isChecked ? MF_CHECKED : 0) | (onClick == null ? MF_GRAYED : 0);
            Append(flags, (UIntPtr)id, Escape(text));
        }

        /// <summary>Adds an item that shows a radio bullet when selected (one choice out of a group).</summary>
        public void AddRadio(string text, bool isSelected, Action onClick)
        {
            Add(text, onClick);
            if (isSelected)
            {
                uint id = _idBase + (uint)_actions.Count;
                CheckMenuRadioItem(_handle, id, id, id, MF_BYCOMMAND);
            }
        }

        public NativeMenu AddSubmenu(string text)
        {
            var submenu = new NativeMenu(_actions, _idBase);
            Append(MF_POPUP, (UIntPtr)(ulong)submenu._handle, Escape(text));
            return submenu;
        }

        public void AddSeparator() => Append(MF_SEPARATOR, UIntPtr.Zero, null);

        private void Append(uint flags, UIntPtr id, string? text)
        {
            if (_insertAtTop)
            {
                InsertMenu(_handle, _insertPosition++, flags | MF_BYPOSITION, id, text);
            }
            else
            {
                AppendMenu(_handle, flags, id, text);
            }
        }

        /// <summary>Shows the menu at the cursor, waits for a choice and runs it.</summary>
        public void Show(IntPtr owner)
        {
            GetCursorPos(out POINT point);
            uint id = TrackPopupMenuEx(_handle, TPM_RETURNCMD | TPM_RIGHTBUTTON, point.X, point.Y, owner, IntPtr.Zero);
            PostMessage(owner, 0 /* WM_NULL */, IntPtr.Zero, IntPtr.Zero); // lets the menu close cleanly
            TryRun(id);
        }

        public void Dispose()
        {
            if (_isRoot)
            {
                DestroyMenu(_handle);
            }
        }

        // "&" marks a mnemonic in Win32 menus; "&&" shows a literal ampersand.
        private static string Escape(string text) => text.Replace("&", "&&");

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT { public int X; public int Y; }

        [DllImport("user32.dll")] private static extern IntPtr CreatePopupMenu();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool AppendMenu(IntPtr hMenu, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool InsertMenu(IntPtr hMenu, uint position, uint uFlags, UIntPtr uIDNewItem, string? lpNewItem);
        [DllImport("user32.dll")] private static extern bool CheckMenuRadioItem(IntPtr hMenu, uint first, uint last, uint check, uint flags);
        [DllImport("user32.dll")] private static extern uint TrackPopupMenuEx(IntPtr hMenu, uint flags, int x, int y, IntPtr hwnd, IntPtr lptpm);
        [DllImport("user32.dll")] private static extern bool DestroyMenu(IntPtr hMenu);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT point);
        [DllImport("user32.dll")] private static extern bool PostMessage(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam);
    }
}
