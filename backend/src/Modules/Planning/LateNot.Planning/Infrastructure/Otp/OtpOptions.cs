namespace LateNot.Planning.Infrastructure.Otp;

public sealed class OtpOptions
{
    public const string SectionName = "Otp";

    /// <summary>Base address of the OpenTripPlanner server.</summary>
    public string BaseUrl { get; set; } = "http://localhost:8080/";
}
