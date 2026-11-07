using System;
using System.Collections.Generic;

namespace YxModDll.Mod
{
    internal sealed class ChatInputHistory
    {
        internal const int Capacity = 100;
        private readonly List<string> entries = new List<string>();
        private int cursor;
        private string draft = string.Empty, recalled;

        internal void Reset()
        {
            cursor = entries.Count;
            draft = string.Empty;
            recalled = null;
        }

        internal void Remember(string text)
        {
            if (!string.IsNullOrWhiteSpace(text) && (entries.Count == 0 || entries[entries.Count - 1] != text))
            {
                entries.Add(text);
                if (entries.Count > Capacity) entries.RemoveAt(0);
            }
            Reset();
        }

        internal string Move(string current, bool older)
        {
            current = current ?? string.Empty;
            // Editing a recalled entry starts a new draft; Down can restore it.
            if (recalled != null && current != recalled) Reset();
            if (cursor == entries.Count) draft = current;
            cursor = Math.Max(0, Math.Min(entries.Count, cursor + (older ? -1 : 1)));
            recalled = cursor == entries.Count ? draft : entries[cursor];
            return recalled;
        }
    }
}
