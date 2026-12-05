using TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;
using TrivyOperator.Dashboard.Application.ImageUpdates.Models;
using TrivyOperator.Dashboard.Application.Shared.Cache.Abstractions;
using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Services;

// the in-memory results read by the query service: every subject of the tick, and the ones no longer kept removed
public sealed class ImageUpdateResultsCacheProcessor(
    ICache<ImageUpdateSubject, ImageUpdateInfo> results
) : IImageUpdateResultsProcessor
{
    public Task Process(ImageUpdateTickResults tickResults, CancellationToken ctx = default)
    {
        foreach ((ImageUpdateSubject subject, ImageUpdateInfo info) in tickResults.Results)
        {
            results[subject] = info;
        }

        foreach (ImageUpdateSubject subject in results.Keys.ToArray())
        {
            if (!tickResults.Results.ContainsKey(subject))
            {
                results.TryRemove(subject, out _);
            }
        }

        return Task.CompletedTask;
    }
}
