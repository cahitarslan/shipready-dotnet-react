namespace App.Application.Common;

/// <summary>
/// The authenticated caller of a use case and the correlation ID of the request. Passed
/// explicitly so ownership checks and audit records never read ambient state.
/// </summary>
public sealed record Actor(Guid UserId, string CorrelationId);
