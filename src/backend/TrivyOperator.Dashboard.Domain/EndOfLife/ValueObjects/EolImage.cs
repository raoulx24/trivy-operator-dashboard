using TrivyOperator.Dashboard.Domain.Trivy.ValueObjects.Shared;

namespace TrivyOperator.Dashboard.Domain.EndOfLife.ValueObjects;

// one running image (digest) and the OS it is built on
public readonly record struct EolImage(Digest Digest, EolSubject Subject);
