// SPDX-License-Identifier: MIT
#if EMBERVALE_KILN_PACKAGE
#pragma warning disable KILNX002 // Kiln's read-only client journal.
using Kiln;

namespace EmbervaleMinimap;

internal enum LoreReadStatus { Unavailable, Pending, Ready }

internal sealed class KilnLoreProgress
{
    private LocalJournalWatch? _watch;
    private LoreProgressKey[]? _keys;
    private LocalJournalStatus? _status;
    private ulong _revision;

    public LoreReadStatus Read(LoreProgressKey[] keys, HashSet<LoreProgressKey> collected)
    {
        if (!ReferenceEquals(keys, _keys))
        {
            Reset();
            collected.Clear();
            _keys = keys;
            try
            {
                if (keys.Length != 0 && LocalJournal.Available)
                {
                    _watch = LocalJournal.Watch(keys.Select(key => KnowledgeQuery.IsSet(key.Id) with
                        { PlayerOnly = key.PlayerOnly != 0 }), KnowledgeMode.Shared, "Embervale lore");
                }
            }
            catch (Exception error) when (error is KilnUnavailableException or InvalidOperationException or ArgumentException)
            {
                // The native reader can still provide a sample for this session.
            }
        }
        if (_watch is null) return LoreReadStatus.Unavailable;

        // Avoid copying the full batch unless Kiln has published a new state.
        if (_status != _watch.Status || _revision != _watch.Revision)
        {
            var reading = _watch.Read();
            _status = reading.Status;
            _revision = reading.Revision;
            collected.Clear();
            if (reading.Status == LocalJournalStatus.Ready)
            {
                for (int index = 0; index < keys.Length; index++)
                    if (reading.IsMet(index)) collected.Add(keys[index]);
            }
        }
        return _status switch
        {
            LocalJournalStatus.Ready => LoreReadStatus.Ready,
            LocalJournalStatus.Off => LoreReadStatus.Unavailable,
            _ => LoreReadStatus.Pending
        };
    }

    public void Reset()
    {
        _watch?.Dispose();
        _watch = null;
        _keys = null;
        _status = null;
        _revision = 0;
    }
}
#endif
