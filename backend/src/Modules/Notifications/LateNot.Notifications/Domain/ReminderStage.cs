namespace LateNot.Notifications.Domain;

public enum ReminderStage
{
    /// <summary>The evening before.</summary>
    EveningBefore = 1,

    /// <summary>A heads-up shortly before it is time to go.</summary>
    LeavingSoon = 2,

    /// <summary>Time to walk out of the door.</summary>
    LeaveNow = 3,

    /// <summary>"Start getting ready". Values are stored in the log: never renumber.</summary>
    GetReady = 4,
}
