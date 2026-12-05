using TrivyOperator.Dashboard.Application.ImageUpdates.Models;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Abstractions;

// an output of an image updates tick (the in-memory results, the digest lifetimes, ...); the hosted service runs all
// of them in parallel, each one isolated: a failing one is logged and does not stop the others
public interface IImageUpdateResultsProcessor
{
    Task Process(ImageUpdateTickResults results, CancellationToken ctx = default);
}
