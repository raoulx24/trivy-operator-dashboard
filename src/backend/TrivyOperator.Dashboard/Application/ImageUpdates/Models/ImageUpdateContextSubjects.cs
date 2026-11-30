using TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;
using TrivyOperator.Dashboard.Domain.Shared.ValueObjects;

namespace TrivyOperator.Dashboard.Application.ImageUpdates.Models;

// the subjects of one context, with the last tick they were seen in its vulnerability reports
// a subject no longer seen is kept for SubjectGraceInMinutes (a report can be gone for a while during a rescan), so
// its result does not disappear and come back; the query service reads the subjects of the current context from here
public sealed record ImageUpdateContextSubjects(IReadOnlyDictionary<ImageUpdateSubject, Timestamp> LastSeenAt);
