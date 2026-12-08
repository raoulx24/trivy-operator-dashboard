using TrivyOperator.Dashboard.Domain.ImageUpdates.Entities;
using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;
using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Models;

// the resolved results of one tick: every kept subject (the excluded ones too), read-only (the processors run in
// parallel on it)
// - IndexChildren: the platform manifests of the upstream indexes the results point to (UpstreamDigest), when fetched;
//   an index is fetched only when a running digest is not that index itself
public sealed record ImageUpdateTickResults(
    Timestamp Now,
    IReadOnlyDictionary<ImageUpdateSubject, ImageUpdateInfo> Results,
    IReadOnlyDictionary<Digest, IReadOnlySet<Digest>> IndexChildren
);
