using TrivyOperator.Dashboard.Application.EndOfLife.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Triggers;

namespace TrivyOperator.Dashboard.Application.EndOfLife.Services;

public sealed class EndOfLifeRefreshTrigger : RefreshTrigger, IEndOfLifeRefreshTrigger;
