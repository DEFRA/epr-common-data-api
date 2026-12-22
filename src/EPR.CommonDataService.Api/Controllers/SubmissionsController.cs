using EPR.CommonDataService.Api.Configuration;
using EPR.CommonDataService.Core.Models.Requests;
using EPR.CommonDataService.Core.Models.Response;
using EPR.CommonDataService.Core.Services;
using EPR.CommonDataService.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using Microsoft.Net.Http.Headers;
using Newtonsoft.Json;
using System.Globalization;
using System.Net;

namespace EPR.CommonDataService.Api.Controllers;

[ApiController]
[Route("api/submissions")]
public class SubmissionsController(ISubmissionsService submissionsService, IOptions<ApiConfig> apiConfig, ILogger<SubmissionsController> logger, IConfiguration config) : ApiControllerBase(apiConfig)
{
    private readonly string? _logPrefix = string.IsNullOrEmpty(config["LogPrefix"]) ? "[EPR.CommonDataService]" : config["LogPrefix"];
    private readonly ApiConfig apiConfig = apiConfig.Value;

    [HttpPost("pom/summary")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(PaginatedResponse<PomSubmissionSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetPomSubmissionsSummaries(SubmissionsSummariesRequest<RegulatorPomDecision> request)
    {
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'pom/summary'", _logPrefix);
        var result = await submissionsService.GetSubmissionPomSummaries(request);

        return Ok(result);
    }

    [HttpPost("registrations/summary")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(PaginatedResponse<RegistrationSubmissionSummary>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetRegistrationsSubmissionsSummaries(SubmissionsSummariesRequest<RegulatorRegistrationDecision> request)
    {
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'registrations/summary'", _logPrefix);
        var result = await submissionsService.GetSubmissionRegistrationSummaries(request);

        return Ok(result);
    }

    /// <summary>
    /// Gets a list of submissions with its aggregated POM data that has been approved after a specific point in time.
    /// </summary>
    /// <param name="approvedAfterDateString">String representing a valid [cref="System.DateTime"] in UTC</param>
    /// <param name="periodYear">Optional submission period year; defaults to the current calculated period year.</param>
    /// <returns>a [cref="System.Collections.Generic.IList&lt;T&gt;"] of [cref="EPR.CommonDataService.Data.Entities.ApprovedSubmissionEntity"]</returns>
    [HttpGet("v1/pom/approved/{approvedAfterDateString}/{periodYear:int?}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IList<ApprovedSubmissionEntity>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetApprovedSubmissionsWithAggregatedPomData(string approvedAfterDateString, int? periodYear = null)
    {
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/pom/approved/{ApprovedAfterDateString}'", _logPrefix, approvedAfterDateString);

        if (!DateTime.TryParse(approvedAfterDateString, CultureInfo.InvariantCulture.DateTimeFormat, DateTimeStyles.AssumeUniversal, out var approvedAfter))
        {
            logger.LogError("{LogPrefix}: SubmissionsController - GetApprovedSubmissionsWithAggregatedPomData: Invalid datetime provided; please make sure it's a valid UTC datetime", _logPrefix);
            ModelState.AddModelError(nameof(approvedAfterDateString), "Invalid datetime provided; please make sure it's a valid UTC datetime");
            return BadRequest(ModelState);
        }

        DateTime now = DateTime.UtcNow.Date;

        var effectivePeriodYear = periodYear ?? (
            now >= new DateTime(now.Year, apiConfig.PomDataSubmissionPeriodStartMonth, apiConfig.PomDataSubmissionPeriodStartDay, 0, 0, 0, DateTimeKind.Utc)
                ? now.Year - 1
                : now.Year - 2);

        var pomDataSubmissionPeriods =
            effectivePeriodYear <= 2024
                ? $"{effectivePeriodYear}-P1,{effectivePeriodYear}-P4"
                : $"{effectivePeriodYear}-H1,{effectivePeriodYear}-H2";

        try
        {
            var approvedSubmissions =
                apiConfig.EnableApprovedSubmissionsMyc
                    ? await submissionsService.GetApprovedSubmissionsWithAggregatedPomDataMyc(effectivePeriodYear, apiConfig.IncludePackagingTypes, apiConfig.IncludePackagingMaterials)
                    : await submissionsService.GetApprovedSubmissionsWithAggregatedPomData(approvedAfter, pomDataSubmissionPeriods, apiConfig.IncludePackagingTypes, apiConfig.IncludePackagingMaterials, "L");

            if (!approvedSubmissions.Any())
            {
                logger.LogError("{LogPrefix}: SubmissionsController - GetApprovedSubmissionsWithAggregatedPomData: The period year {PeriodYear} did not return any submissions", _logPrefix, effectivePeriodYear);
                return NoContent();
            }

            return Ok(approvedSubmissions);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetApprovedSubmissionsWithAggregatedPomData: Get Approved Submissions request TimedOut - Exception {Ex}", _logPrefix, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetApprovedSubmissionsWithAggregatedPomData: Get Approved Submissions request Failed - Exception {Error}", _logPrefix, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    /// <summary>
    /// Gets a list of approved submissions with their MYC obligation details for a given period year.
    /// </summary>
    /// <param name="periodYear">The submission period year to return obligation data for.</param>
    /// <returns>a [cref="System.Collections.Generic.IList&lt;T&gt;"] of [cref="EPR.CommonDataService.Data.Entities.ApprovedSubmissionWithObligationsEntity"]</returns>
    [HttpGet("v1/pom/approved-submissions/{periodYear}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IList<ApprovedSubmissionWithObligationsEntity>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetApprovedSubmissionsWithObligations(int periodYear)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["LogPrefix"] = _logPrefix,
            ["PeriodYear"] = periodYear
        });

        return await ApprovedSubmissionsWithObligationsResult(() =>
            submissionsService.GetApprovedSubmissionsMycWithObligations(periodYear, apiConfig.IncludePackagingTypes, apiConfig.IncludePackagingMaterials));
    }

    /// <summary>
    /// Gets the approved submissions with their MYC obligation details for one submitting organisation in a given period year:
    /// every producer it submitted for. A direct registrant returns itself and any subsidiaries; a compliance scheme returns its members.
    /// </summary>
    /// <param name="periodYear">The submission period year to return obligation data for.</param>
    /// <param name="organisationId">The submitter's external ID: a direct registrant's organisation ID, or a compliance scheme's ID.</param>
    /// <returns>a [cref="System.Collections.Generic.IList&lt;T&gt;"] of [cref="EPR.CommonDataService.Data.Entities.ApprovedSubmissionWithObligationsEntity"]</returns>
    [HttpGet("v1/pom/approved-submissions/{periodYear}/organisation/{organisationId:guid}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(IList<ApprovedSubmissionWithObligationsEntity>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetApprovedSubmissionsWithObligationsForOrganisation(int periodYear, Guid organisationId)
    {
        using var logScope = logger.BeginScope(new Dictionary<string, object?>
        {
            ["LogPrefix"] = _logPrefix,
            ["PeriodYear"] = periodYear,
            ["OrganisationId"] = organisationId
        });

        return await ApprovedSubmissionsWithObligationsResult(() =>
            submissionsService.GetApprovedSubmissionsMycWithObligationsForOrganisation(periodYear, organisationId));
    }

    /// <summary>
    /// How long a caller may reuse an approved-submissions answer, sent as Cache-Control max-age (SUB-491). Synapse
    /// refreshes hourly, so an answer reused for this long misses at most one refresh. Errors are not cached.
    /// </summary>
    public static readonly TimeSpan ApprovedSubmissionsMaxAge = TimeSpan.FromHours(1);

    private async Task<IActionResult> ApprovedSubmissionsWithObligationsResult(Func<Task<IList<ApprovedSubmissionWithObligationsEntity>>> getApprovedSubmissions)
    {
        logger.LogInformation("Getting approved submissions with obligations");

        try
        {
            var approvedSubmissions = await getApprovedSubmissions();

            Response.GetTypedHeaders().CacheControl = new CacheControlHeaderValue { MaxAge = ApprovedSubmissionsMaxAge };

            if (!approvedSubmissions.Any())
            {
                logger.LogError("No approved submissions found for the period year");
                return NoContent();
            }

            return Ok(approvedSubmissions);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "Getting approved submissions with obligations timed out");
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Getting approved submissions with obligations failed");
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    [HttpGet("organisation-registrations/{NationId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(PaginatedResponse<OrganisationRegistrationSummaryDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetOrganisationRegistrationSubmissions([FromRoute] int NationId, [FromQuery] OrganisationRegistrationFilterRequest filter)
    {
        string filterAsJson = System.Text.Json.JsonSerializer.Serialize(filter);
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/organisation-registrations/{NationId}'", _logPrefix, NationId);

        try
        {
            if (NationId < 1 || NationId > 4)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissions: Invalid NationId provided; please make sure it's a valid nationid (1-4) {NationId}", _logPrefix, NationId);
                ModelState.AddModelError(nameof(NationId), "NationID must be a valid and supported nation id");
                return ValidationProblem(ModelState);
            }

            if (!ModelState.IsValid)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissions: Invalid filter model provided; please make sure page details are provided: {QueryString}", _logPrefix, filterAsJson);
                return ValidationProblem(ModelState);
            }

            var organisationRegistrations = await submissionsService.GetOrganisationRegistrationSubmissionSummaries(NationId, filter);

            if (organisationRegistrations is null || organisationRegistrations.Items.Count == 0)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissions: The filters provided did not return any submissions. {NationId}/{Querystring}", _logPrefix, NationId, filterAsJson);
                return NoContent();
            }

            return Ok(organisationRegistrations);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissions: The filters provided caused a timeout exception. {NationId}/{Querystring}: Error: {ErrorMessage}", _logPrefix, NationId, filterAsJson, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissions: The filters provided caused an exception. {NationId}/{Querystring}: Error: {ErrorMessage}", _logPrefix, NationId, filterAsJson, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    [HttpGet("organisation-registration-submission/{SubmissionId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(OrganisationRegistrationDetailsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<IActionResult> GetOrganisationRegistrationSubmissionDetails([FromRoute] Guid? SubmissionId)
    {
        var sanitisedSubmissionId = SubmissionId?.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/organisation-registration-submission/{SubmissionId}'", _logPrefix, sanitisedSubmissionId);

        try
        {
            if (!SubmissionId.HasValue)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissionDetails: Invalid SubmissionId provided; please make sure it's a valid Guid", _logPrefix);
                ModelState.AddModelError(nameof(SubmissionId), "SubmissionId must be a valid Guid");
                return ValidationProblem(ModelState);
            }

            var submissiondetails = await submissionsService.GetOrganisationRegistrationSubmissionDetails(new OrganisationRegistrationDetailRequest { SubmissionId = SubmissionId.Value });

            if (submissiondetails is null)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissionDetails: The SubmissionId provided did not return a submission. {SubmissionId}", _logPrefix, sanitisedSubmissionId);
                return NoContent();
            }

            return Ok(submissiondetails);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissionDetails: The SubmissionId caused a timeout exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, sanitisedSubmissionId, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetOrganisationRegistrationSubmissionDetails: The SubmissionId caused an exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, sanitisedSubmissionId, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    [HttpGet("pom-resubmission-paycal-parameters/{SubmissionId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(PomResubmissionPaycalParametersDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status428PreconditionRequired)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    [ProducesResponseType(StatusCodes.Status412PreconditionFailed)]
    public async Task<ActionResult<PomResubmissionPaycalParametersDto>> POMResubmission_PaycalParameters([FromRoute] Guid SubmissionId, [FromQuery] Guid? ComplianceSchemeId)
    {
        var sanitisedSubmissionId = SubmissionId.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);
        var sanitisedComplianceSchemeId = ComplianceSchemeId?.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);

        if (!string.IsNullOrWhiteSpace(sanitisedComplianceSchemeId))
        {
            logger.LogInformation("{LogPrefix}: SubmissionsController - Api Route 'v1/pom-resubmission-paycal-parameters/{SubmissionId}?{ComplianceSchemeId}: Get resubmissions paycal parameters for Submission and ComplianceScheme", _logPrefix, sanitisedSubmissionId, sanitisedComplianceSchemeId);
        }
        else
        {
            logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/pom-resubmission-paycal-parameters/{SubmissionId}'", _logPrefix, sanitisedSubmissionId);
        }

        try
        {
            PomResubmissionPaycalParametersDto? dbResult = await submissionsService.GetResubmissionPaycalParameters(sanitisedSubmissionId, sanitisedComplianceSchemeId);

            if (dbResult is null)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - POMResubmission_PaycalParameters: The SubmissionId provided did not return a value. {SubmissionId}", _logPrefix, sanitisedSubmissionId);
                return NoContent();
            }

            if (!dbResult.ReferenceFieldAvailable)
            {
                logger.LogError("The DB for POM Resubmissions isn't updated with the expected Schema changes.");
                return StatusCode(StatusCodes.Status412PreconditionFailed, "Db Schema isn't updated to include PomResubmission ReferenceNumber");
            }

            if (string.IsNullOrWhiteSpace(dbResult.Reference))
            {
                logger.LogError("The data for POM Resubmissions {SubmissionId} doesn't have a required reference number.", sanitisedSubmissionId);
                return StatusCode(StatusCodes.Status428PreconditionRequired, "No Reference number found for this submission.  Is Data Syncronised?");
            }

            return Ok(dbResult);
        }
        catch (Exception ex)
        {
            var statusCode = StatusCodes.Status500InternalServerError;
            if (ex is TimeoutException)
            {
                statusCode = StatusCodes.Status504GatewayTimeout;
            }

            logger.LogError(ex, "{LogPrefix}: SubmissionsController - POMResubmission_PaycalParameters: The SubmissionId caused an exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, sanitisedSubmissionId, ex.Message);
            return StatusCode(statusCode, ex.Message);
        }
    }

    [HttpGet("is_pom_resubmission_synchronised/{FileId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status428PreconditionRequired)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<bool>> IsPOMResubmissionSynchronised([FromRoute] Guid FileId)
    {
        var sanitisedFileId = FileId.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/is_pom_resubmission_synchronised/{FileId}'", _logPrefix, sanitisedFileId);

        try
        {
            bool? dbRet = await submissionsService.IsCosmosDataAvailable(null, sanitisedFileId);

            if (!dbRet.HasValue)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - IsPOMResubmissionSynchronised: The FileId provided did not return a value. {SubmissionId}", _logPrefix, sanitisedFileId);
                return Ok(false);
            }

            if (dbRet.GetValueOrDefault(false))
            {
                // verify that the file id is in CompanyDetails and the app schema has a packaging reference number
                dbRet = await submissionsService.IsPOMResubmissionDataSynchronised(sanitisedFileId);

                return Ok(dbRet);
            }

            return Ok(dbRet);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - IsPOMResubmissionSynchronised: The FileId caused a timeout exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, sanitisedFileId, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - IsPOMResubmissionSynchronised: The FileId caused an exception. {FileId}: Error: {ErrorMessage}", _logPrefix, sanitisedFileId, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    [HttpGet("is_file_synced_with_cosmos/{FileId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status428PreconditionRequired)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<bool>> IsCosmosFileSynchronised([FromRoute] Guid FileId)
    {
        var sanitisedFileId = FileId.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/is_file_synced_with_cosmos/{FileId}'", _logPrefix, sanitisedFileId);

        try
        {
            bool? dbRet = await submissionsService.IsCosmosDataAvailable(null, sanitisedFileId);

            if (!dbRet.HasValue)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - IsCosmosFileSynchronised: The FileId provided did not return a value. {SubmissionId}", _logPrefix, sanitisedFileId);
                return Ok(false);
            }

            return Ok(dbRet);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - IsCosmosFileSynchronised: The FileId caused a timeout exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, sanitisedFileId, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - IsCosmosFileSynchronised: The FileId caused an exception. {FileId}: Error: {ErrorMessage}", _logPrefix, sanitisedFileId, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    [HttpGet("get_actual_submission_period/{submissionId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(PoMActualSubmissionPeriod), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<PoMActualSubmissionPeriod>> GetActualSubmissionPeriod([FromRoute] Guid submissionId, [FromQuery] string submissionPeriod)
    {
        var sanitisedSubmissionId = submissionId.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);

        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/get_actual_submission_period/{SubmissionId}/{SubmissionPeriod}'", _logPrefix, submissionId, submissionPeriod);

        try
        {
            string? dbRet = await submissionsService.GetActualSubmissionPeriod(sanitisedSubmissionId, WebUtility.UrlDecode(submissionPeriod));
            return Ok(new PoMActualSubmissionPeriod() { ActualSubmissionPeriod = dbRet });
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetActualSubmissionPeriod: Timeout exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, submissionId, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - GetActualSubmissionPeriod: {SubmissionId}: Error: {ErrorMessage}", _logPrefix, submissionId, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }

    [HttpGet("is_submission_synced_with_cosmos/{SubmissionId}")]
    [Produces("application/json")]
    [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status428PreconditionRequired)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status504GatewayTimeout)]
    [ProducesResponseType(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<bool>> IsSubmissionSynchronised([FromRoute] Guid SubmissionId)
    {
        var sanitisedSubmissionId = SubmissionId.ToString("D").Replace("\r", string.Empty).Replace("\n", string.Empty);
        logger.LogInformation("{LogPrefix}: SubmissionsController: Api Route 'v1/is_submission_synced_with_cosmos/{FileId}'", _logPrefix, sanitisedSubmissionId);

        try
        {
            bool? dbRet = await submissionsService.IsCosmosDataAvailable(sanitisedSubmissionId, null);

            if (!dbRet.HasValue)
            {
                logger.LogError("{LogPrefix}: SubmissionsController - IsSubmissionSynchronised: The SubmissionId provided did not return a value. {SubmissionId}", _logPrefix, sanitisedSubmissionId);
                return Ok(false);
            }

            return Ok(dbRet);
        }
        catch (TimeoutException ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - IsSubmissionSynchronised: The SubmissionId caused a timeout exception. {SubmissionId}: Error: {ErrorMessage}", _logPrefix, sanitisedSubmissionId, ex.Message);
            return StatusCode(StatusCodes.Status504GatewayTimeout, ex.Message);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "{LogPrefix}: SubmissionsController - IsSubmissionSynchronised: The SubmissionId caused an exception. {FileId}: Error: {ErrorMessage}", _logPrefix, sanitisedSubmissionId, ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError, ex.Message);
        }
    }
}
