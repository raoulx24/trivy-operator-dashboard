namespace TrivyOperator.Dashboard.Domain.ImageUpdates.ValueObjects;

public enum ImageUpdateStatus
{
    // seen in the reports, not checked yet
    Pending,
    // at least one of the two checks has an outcome
    Checked,
    // shown, but never checked against the registry (see ImageExclusionReason)
    Excluded,
    // both checks failed
    Error,
}

public enum ImageExclusionReason
{
    // the registry is in the deny list
    RegistryDenied,
    // the allow list is not empty and the registry is not in it
    RegistryNotAllowed,
    // a tag that is not a version (latest, main, stable, alpine-3.23): Trivy pulls such a tag again when it scans,
    // so the report's digest may be the registry's current image, not the running one, and a comparison with the
    // registry says nothing about the running pod; checked only when the image is pinned by digest, which the
    // reports do not tell (so, for now, never)
    FloatingTag,
    // referenced by digest only: there is no tag to compare with
    DigestOnly,
    // a pre-release version (10.6.0-alpha.42, 2.0.0-rc1, 8.0.0-SNAPSHOT, see TagVersion.IsPreRelease): its suffix is
    // never shared by a newer tag, so a comparison would always say "none newer"
    PreRelease,
}

// check A: does the running digest still match what the tag points to
public enum TagDigestState
{
    Pending,
    // the running digest is the tag's digest, or one of the platform manifests of the tag's index
    Current,
    // the tag points to another image now (rebuilt or retagged)
    Moved,
    // not checked (see ImageExclusionReason)
    NotComparable,
    Error,
}

// check B: are there newer tags of the same shape
public enum NewerTagState
{
    Pending,
    None,
    Available,
    // not checked (see ImageExclusionReason)
    NotComparable,
    Error,
    // the tag list was cut at MaxTagsPerRepository and no newer tag was found in the part read: the registries list
    // the tags in lexical order, so the newer ones may be past the cut (not None, which would be wrong then)
    Incomplete,
}
