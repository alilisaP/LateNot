using LateNot.Live.Infrastructure.Gtfs;
using NodaTime;

namespace LateNot.Live.Features.Trips;

/// <summary>The currently loaded timetables. The reload worker writes; the rest reads. The index is replaced as a whole.</summary>
public sealed class ScheduleIndexHolder
{
    private readonly object _gate = new();
    private ScheduleIndex _index = ScheduleIndex.Empty;
    private bool _loaded;
    private string? _error;
    private IReadOnlyList<LocalDate> _wantedDates = [];
    private DateTime _sourceWriteTimeUtc;

    public ScheduleIndex Index { get { lock (_gate) return _index; } }
    public bool IsLoaded { get { lock (_gate) return _loaded; } }
    public string? LastError { get { lock (_gate) return _error; } }

    /// <summary>Whether the timetables have to be read again: nothing loaded yet, the file changed, or the days we need moved on.</summary>
    public bool NeedsReload(DateTime sourceWriteTimeUtc, IReadOnlyList<LocalDate> wantedDates)
    {
        lock (_gate)
            return !_loaded || _sourceWriteTimeUtc != sourceWriteTimeUtc || !_wantedDates.SequenceEqual(wantedDates);
    }

    public void Set(ScheduleIndex index, DateTime sourceWriteTimeUtc, IReadOnlyList<LocalDate> wantedDates)
    {
        lock (_gate)
        {
            _index = index;
            _loaded = true;
            _error = null;
            _sourceWriteTimeUtc = sourceWriteTimeUtc;
            _wantedDates = wantedDates;
        }
    }

    /// <summary>Keeps whatever is loaded (an old timetable beats none) and remembers why the reload failed.</summary>
    public void RecordError(string error)
    {
        lock (_gate) _error = error;
    }
}
