using LateNot.SharedKernel;
using NodaTime;

namespace LateNot.Notifications.Domain;

/// <summary>The baseline later plans are compared with: what the user last heard, and how many change messages they got.</summary>
public class PlanNotice : IOwnedByUser
{
    private PlanNotice() { }

    public PlanNotice(Guid eventId, Instant occurrenceStart, PlanSnapshot snapshot, Instant now)
    {
        Id = Guid.NewGuid();
        EventId = eventId;
        OccurrenceStart = occurrenceStart;
        Apply(snapshot, now);
    }

    public Guid Id { get; private set; }
    public Guid OwnerId { get; private set; }
    public Guid EventId { get; private set; }
    public Instant OccurrenceStart { get; private set; }
    public Instant LeaveAt { get; private set; }
    public string Signature { get; private set; } = "";
    public bool Late { get; private set; }
    public Instant UpdatedAt { get; private set; }
    public int Notices { get; private set; }
    public Instant? LastNoticeAt { get; private set; }

    public PlanSnapshot Snapshot => new(LeaveAt, Signature, Late);
    public ChangeHistory History => new(Notices, LastNoticeAt);

    /// <summary>Set by a staged reminder or first sighting; no change message is counted.</summary>
    public void Told(PlanSnapshot snapshot, Instant now) => Apply(snapshot, now);

    /// <summary>Set when a change message was sent.</summary>
    public void Changed(PlanSnapshot snapshot, Instant now)
    {
        Apply(snapshot, now);
        Notices++;
        LastNoticeAt = now;
    }

    private void Apply(PlanSnapshot snapshot, Instant now)
    {
        LeaveAt = snapshot.LeaveAt;
        Signature = snapshot.Signature;
        Late = snapshot.Late;
        UpdatedAt = now;
    }
}
