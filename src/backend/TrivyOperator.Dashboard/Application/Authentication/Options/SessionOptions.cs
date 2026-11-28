namespace TrivyOperator.Dashboard.Application.Authentication.Options;

// the sessions live in memory (single instance): a restart drops them, the next request is challenged again
// IdleTimeoutMinutes - sliding, renewed by activity
// AbsoluteTimeoutHours - counted from the sign-in; activity does not extend it
public class SessionOptions
{
    public int IdleTimeoutMinutes { get; init; } = 60;
    public int AbsoluteTimeoutHours { get; init; } = 12;
}
