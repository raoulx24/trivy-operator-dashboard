using Serilog.Context;
using TrivyOperator.Dashboard.Composition.Configuration;
using TrivyOperator.Dashboard.Infrastructure.Authentication;

namespace TrivyOperator.Dashboard.Composition.Authentication;

public static class AuthenticationPipelineExtensions
{
    // after routing and CORS, and after the swagger/metrics middleware, so those stay open (they are not endpoints;
    // the fallback endpoint would otherwise match /metrics and /swagger and require a signed-in user)
    public static void UseAuthenticationPipeline(this WebApplication app)
    {
        if (!app.Configuration.LoadUseAuthentication())
        {
            return;
        }

        app.UseAuthentication();

        // the user on every log line written inside the request (the 401/403 too, hence before authorization)
        app.Use(async (context, next) =>
            {
                string? user = AuthenticatedUserDescriber.Describe(context.User);

                if (user is null)
                {
                    await next(context);
                    return;
                }

                using (LogContext.PushProperty("AuthenticatedUser", user))
                {
                    await next(context);
                }
            }
        );

        app.UseAuthorization();
    }
}
