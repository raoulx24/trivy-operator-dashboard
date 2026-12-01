using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Triggers;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

public sealed class ImageUpdatesRefreshTrigger : RefreshTrigger, IImageUpdatesRefreshTrigger;
