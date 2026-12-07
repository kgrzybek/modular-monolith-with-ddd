namespace CompanyName.MyMeetings.Modules.UserAccess.Infrastructure.Configuration.Identity;

/// <summary>
/// The configured secret of the <c>ro.client</c> client.
/// </summary>
/// <param name="Value">The secret.</param>
internal sealed record ClientSecret(string Value);
