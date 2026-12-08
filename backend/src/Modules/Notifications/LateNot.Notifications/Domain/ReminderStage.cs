namespace LateNot.Notifications.Domain;

/// <summary>The staged reminders sent for each event occurrence. "Changed plan" is added with live re-planning.</summary>
public enum ReminderStage
{
    /// <summary>The evening before: "tomorrow you leave at 08:15 for PJATK".</summary>
    EveningBefore = 1,

    /// <summary>A heads-up sho rtly before it is time to go.</summary>
    LeavingSoon = 2,

    /// <summary>It is time to walk out of the door.</summary>
    LeaveNow = 3,

    /// <summary>
    /// "Start getting ready", a fixed time before the event. The number is only a stable id stored in the log
    /// (4 so earlier rows keep their meaning); chronological order comes from the due times, not from these values.
    /// </summary>
    GetReady = 4,
}
