using TrivyOperator.Dashboard.Application.Home.Queries.Models;
using TrivyOperator.Dashboard.Application.Home.Queries.Services.Abstractions;
using TrivyOperator.Dashboard.Application.Shared.Queries.Services;

namespace TrivyOperator.Dashboard.Application.Home.Queries.Services;

// multi-context and file repository: they get a different home page, these searches have nothing to return
public class HomeSearchNullService : QueryNullService, IHomeSearchService
{
    private const string Reason = "The home page data is available only for the default context";

    public Task<HomeWhereIsVulnerabilityDto> FindVulnerability(
        string query,
        HomeFilter filter,
        CancellationToken ctx = default
    ) =>
        Task.FromResult(new HomeWhereIsVulnerabilityDto(false, Reason, query, null, 0, []));

    public Task<HomeWhereIsVulnerabilityDetailDto> FindVulnerabilityDetailed(
        string vulnerabilityId,
        HomeFilter filter,
        CancellationToken ctx = default
    ) =>
        Task.FromResult(new HomeWhereIsVulnerabilityDetailDto(false, Reason, vulnerabilityId, null, null));

    public Task<HomeWhereIsPackageDto> FindPackage(string query, HomeFilter filter, CancellationToken ctx = default) =>
        Task.FromResult(new HomeWhereIsPackageDto(false, Reason, query, null, string.Empty, 0, []));

    public Task<HomeWhereIsPackageDetailDto> FindPackageDetailed(
        string packageKey,
        string version,
        HomeFilter filter,
        CancellationToken ctx = default
    ) =>
        Task.FromResult(new HomeWhereIsPackageDetailDto(false, Reason, packageKey, version, null, null));

    public Task<HomeWhereIsLicenseDto> FindLicense(string query, HomeFilter filter, CancellationToken ctx = default) =>
        Task.FromResult(new HomeWhereIsLicenseDto(false, Reason, query, null, 0, []));

    public Task<HomeWhereIsLicenseDetailDto> FindLicenseDetailed(
        string license,
        HomeFilter filter,
        CancellationToken ctx = default
    ) =>
        Task.FromResult(new HomeWhereIsLicenseDetailDto(false, Reason, license, null, null));

    public Task<HomeWhereIsCheckDto> FindCheck(string query, HomeFilter filter, CancellationToken ctx = default) =>
        Task.FromResult(new HomeWhereIsCheckDto(false, Reason, query, null, 0, []));

    public Task<HomeWhereIsCheckDetailDto> FindCheckDetailed(
        string family,
        string checkId,
        HomeFilter filter,
        CancellationToken ctx = default
    ) =>
        Task.FromResult(new HomeWhereIsCheckDetailDto(false, Reason, family, checkId, null, null));
}
