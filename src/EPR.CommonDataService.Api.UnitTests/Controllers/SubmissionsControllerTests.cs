using AutoFixture;
using EPR.CommonDataService.Api.Configuration;
using EPR.CommonDataService.Core.Models.Requests;
using EPR.CommonDataService.Core.Models.Response;
using EPR.CommonDataService.Core.Services;
using EPR.CommonDataService.Data.Entities;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Moq;
using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace EPR.CommonDataService.Api.UnitTests.Controllers;

[ExcludeFromCodeCoverage]
[TestClass]
public class SubmissionsControllerTests
{
    private readonly Mock<ILogger<SubmissionsController>> _logger = new();
    private SubmissionsController _submissionsController = null!;
    private readonly Mock<ISubmissionsService> _mockSubmissionsService = new();
    private readonly Mock<IOptions<ApiConfig>> _apiConfigOptionsMock = new();
    private readonly Mock<IConfiguration> _configurationMock = new Mock<IConfiguration>();

    private Fixture _fixture = null!;

    [TestInitialize]
    public void Setup()
    {
        _fixture = new Fixture();

        _apiConfigOptionsMock
            .Setup(x => x.Value)
            .Returns(new ApiConfig
            {
                BaseProblemTypePath = "https://dummytest/",
            });

        _configurationMock.Setup(c => c["LogPrefix"]).Returns("[EPR.CommonDataService]");

        _submissionsController = new SubmissionsController(_mockSubmissionsService.Object, _apiConfigOptionsMock.Object, _logger.Object, _configurationMock.Object)
        {
            ControllerContext = new ControllerContext
            {
                HttpContext = new DefaultHttpContext()
            }
        };
    }

    [TestMethod]
    public async Task GetPomSubmissionsSummaries_ReturnsResponse()
    {
        // Arrange
        var request = _fixture.Create<SubmissionsSummariesRequest<RegulatorPomDecision>>();
        var serviceResponse = _fixture.Create<PaginatedResponse<PomSubmissionSummary>>();

        _mockSubmissionsService.Setup(service => service.GetSubmissionPomSummaries(request))
            .ReturnsAsync(serviceResponse);

        // Act
        var result = await _submissionsController.GetPomSubmissionsSummaries(request) as ObjectResult;

        // Assert
        result.Should().NotBeNull();
        result?.Value.Should().BeEquivalentTo(serviceResponse);
    }

    [TestMethod]
    public async Task GetRegistrationSubmissionsSummaries_ReturnsResponse()
    {
        // Arrange
        var request = _fixture.Create<SubmissionsSummariesRequest<RegulatorRegistrationDecision>>();
        var serviceResponse = _fixture.Create<PaginatedResponse<RegistrationSubmissionSummary>>();

        _mockSubmissionsService.Setup(service => service.GetSubmissionRegistrationSummaries(request))
            .ReturnsAsync(serviceResponse);

        // Act
        var result = await _submissionsController.GetRegistrationsSubmissionsSummaries(request) as ObjectResult;

        // Assert
        result.Should().NotBeNull();
        result?.Value.Should().BeEquivalentTo(serviceResponse);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenValidDateString_ReturnsOk()
    {
        // Arrange
        var expectedResponse = _fixture.Create<IList<ApprovedSubmissionEntity>>();

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(expectedResponse);

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData(DateTime.UtcNow.ToString(CultureInfo.InvariantCulture));

        // Assert
        result.Should().NotBeNull().And.BeOfType<OkObjectResult>();
        ((OkObjectResult)result).Value.Should().Be(expectedResponse);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenPeriodYearOmitted_UsesCalculatedYear()
    {
        var config = _apiConfigOptionsMock.Object.Value;
        var today = DateTime.UtcNow.Date;
        var start = new DateTime(today.Year, config.PomDataSubmissionPeriodStartMonth, config.PomDataSubmissionPeriodStartDay, 0, 0, 0, DateTimeKind.Utc);
        var expectedYear = today >= start ? today.Year - 1 : today.Year - 2;
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(expectedYear, It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionEntity>>());

        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData("2025-11-01");

        result.Should().BeOfType<OkObjectResult>();
        _mockSubmissionsService.Verify(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(expectedYear, It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [DataTestMethod]
    [DataRow(2024)]
    [DataRow(2026)]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenPeriodYearProvided_PassesItToMycService(int periodYear)
    {
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(periodYear, It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionEntity>>());

        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData("2025-11-01", periodYear);

        result.Should().BeOfType<OkObjectResult>();
        _mockSubmissionsService.Verify(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(periodYear, It.IsAny<string>(), It.IsAny<string>()), Times.Once);
    }

    [DataTestMethod]
    [DataRow(2024, "2024-P1,2024-P4")]
    [DataRow(2026, "2026-H1,2026-H2")]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenPeriodYearProvided_PassesPeriodsToLegacyService(int periodYear, string periods)
    {
        _apiConfigOptionsMock.Setup(x => x.Value).Returns(new ApiConfig { EnableApprovedSubmissionsMyc = false });
        var controller = new SubmissionsController(_mockSubmissionsService.Object, _apiConfigOptionsMock.Object, _logger.Object, _configurationMock.Object);
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsWithAggregatedPomData(It.IsAny<DateTime>(), periods, It.IsAny<string>(), It.IsAny<string>(), "L"))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionEntity>>());

        var result = await controller.GetApprovedSubmissionsWithAggregatedPomData("2025-11-01", periodYear);

        result.Should().BeOfType<OkObjectResult>();
        _mockSubmissionsService.Verify(x => x.GetApprovedSubmissionsWithAggregatedPomData(It.IsAny<DateTime>(), periods, It.IsAny<string>(), It.IsAny<string>(), "L"), Times.Once);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_EnableApprovedSubmissionsMyc_isFalse()
    {
        // Arrange
        var expectedResponse = _fixture.Create<IList<ApprovedSubmissionEntity>>();

        _apiConfigOptionsMock
            .Setup(x => x.Value)
            .Returns(new ApiConfig
            {
                BaseProblemTypePath = "https://dummytest/",
                EnableApprovedSubmissionsMyc = false
            });

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsWithAggregatedPomData(It.IsAny<DateTime>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(),  It.IsAny<string>()))
            .ReturnsAsync(expectedResponse);

        var _submissionsController2 = new SubmissionsController(
            _mockSubmissionsService.Object,
            _apiConfigOptionsMock.Object,
            _logger.Object,
            _configurationMock.Object);

        // Act
        var result = await _submissionsController2.GetApprovedSubmissionsWithAggregatedPomData(DateTime.UtcNow.ToString(CultureInfo.InvariantCulture));

        // Assert
        result.Should().NotBeNull().And.BeOfType<OkObjectResult>();
        ((OkObjectResult)result).Value.Should().Be(expectedResponse);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenNoApprovedSubmissionsForValidDate_ReturnsNoContent()
    {
        // Arrange
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<ApprovedSubmissionEntity>());

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData(DateTime.UtcNow.ToString(CultureInfo.InvariantCulture));

        // Assert
        result.Should().NotBeNull().And.BeOfType<NoContentResult>();
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenInvalidDateString_ReturnsBadRequest()
    {
        // Arrange
        string[] expectedErrorMessage = new[] { "Invalid datetime provided; please make sure it's a valid UTC datetime" };
        var expectedError = new Dictionary<string, string[]> { { "approvedAfterDateString", expectedErrorMessage } };

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData("invalid date string");

        // Assert
        result.Should().NotBeNull().And.BeOfType<BadRequestObjectResult>();
        ((BadRequestObjectResult)result).Value.Should().BeEquivalentTo(expectedError);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenTimeoutExceptionThrown_ReturnsGatewayTimeout()
    {
        // Arrange
        var expectedErrorMessage = "The operation has timed out.";

        _mockSubmissionsService.Setup(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>())).ThrowsAsync(new TimeoutException(expectedErrorMessage));

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData(DateTime.UtcNow.ToString(CultureInfo.InvariantCulture));

        // Assert
        result.Should().NotBeNull().And.BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
        objectResult.Value.Should().Be(expectedErrorMessage);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithAggregatedPomData_WhenExceptionThrown_ReturnsInternalServerError()
    {
        // Arrange
        var expectedErrorMessage = "An unexpected error occurred.";

        _mockSubmissionsService.Setup(x => x.GetApprovedSubmissionsWithAggregatedPomDataMyc(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>())).ThrowsAsync(new Exception(expectedErrorMessage));

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithAggregatedPomData(DateTime.UtcNow.ToString(CultureInfo.InvariantCulture));

        // Assert
        result.Should().NotBeNull().And.BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        objectResult.Value.Should().Be(expectedErrorMessage);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_WhenApprovedSubmissionsExist_ReturnsOk()
    {
        // Arrange
        var expectedResponse = _fixture.Create<IList<ApprovedSubmissionWithObligationsEntity>>();

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(expectedResponse);

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        // Assert
        result.Should().NotBeNull().And.BeOfType<OkObjectResult>();
        ((OkObjectResult)result).Value.Should().Be(expectedResponse);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_WhenNoApprovedSubmissions_ReturnsNoContent()
    {
        // Arrange
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(new List<ApprovedSubmissionWithObligationsEntity>());

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        // Assert
        result.Should().NotBeNull().And.BeOfType<NoContentResult>();
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_WhenTimeoutExceptionThrown_ReturnsGatewayTimeout()
    {
        // Arrange
        var expectedErrorMessage = "The operation has timed out.";

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new TimeoutException(expectedErrorMessage));

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        // Assert
        result.Should().NotBeNull().And.BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
        objectResult.Value.Should().Be(expectedErrorMessage);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_WhenExceptionThrown_ReturnsInternalServerError()
    {
        // Arrange
        var expectedErrorMessage = "An unexpected error occurred.";

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception(expectedErrorMessage));

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        // Assert
        result.Should().NotBeNull().And.BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        objectResult.Value.Should().Be(expectedErrorMessage);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_LogsWithinAScopeForThePeriodYear()
    {
        // Arrange
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionWithObligationsEntity>>());

        // Act
        await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        // Assert
        _logger.Verify(x => x.BeginScope(It.Is<Dictionary<string, object?>>(scope =>
            Equals(scope["PeriodYear"], 2025) && scope.ContainsKey("LogPrefix"))), Times.Once);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_WhenApprovedSubmissionsExist_ReturnsOk()
    {
        // Arrange
        var organisationId = Guid.NewGuid();
        var expectedResponse = _fixture.Create<IList<ApprovedSubmissionWithObligationsEntity>>();

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(2025, organisationId))
            .ReturnsAsync(expectedResponse);

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, organisationId);

        // Assert
        result.Should().NotBeNull().And.BeOfType<OkObjectResult>();
        ((OkObjectResult)result).Value.Should().Be(expectedResponse);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_WhenNoApprovedSubmissions_ReturnsNoContent()
    {
        // Arrange
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(It.IsAny<int>(), It.IsAny<Guid>()))
            .ReturnsAsync(new List<ApprovedSubmissionWithObligationsEntity>());

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, Guid.NewGuid());

        // Assert
        result.Should().NotBeNull().And.BeOfType<NoContentResult>();
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_WhenTimeoutExceptionThrown_ReturnsGatewayTimeout()
    {
        // Arrange
        var expectedErrorMessage = "The operation has timed out.";

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(It.IsAny<int>(), It.IsAny<Guid>()))
            .ThrowsAsync(new TimeoutException(expectedErrorMessage));

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, Guid.NewGuid());

        // Assert
        result.Should().NotBeNull().And.BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
        objectResult.Value.Should().Be(expectedErrorMessage);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_WhenExceptionThrown_ReturnsInternalServerError()
    {
        // Arrange
        var expectedErrorMessage = "An unexpected error occurred.";

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(It.IsAny<int>(), It.IsAny<Guid>()))
            .ThrowsAsync(new Exception(expectedErrorMessage));

        // Act
        var result = await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, Guid.NewGuid());

        // Assert
        result.Should().NotBeNull().And.BeOfType<ObjectResult>();
        var objectResult = (ObjectResult)result;
        objectResult.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
        objectResult.Value.Should().Be(expectedErrorMessage);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_LogsWithinAScopeForThePeriodYearAndOrganisation()
    {
        // Arrange
        var organisationId = Guid.NewGuid();

        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(It.IsAny<int>(), It.IsAny<Guid>()))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionWithObligationsEntity>>());

        // Act
        await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, organisationId);

        // Assert
        _logger.Verify(x => x.BeginScope(It.Is<Dictionary<string, object?>>(scope =>
            Equals(scope["PeriodYear"], 2025) && Equals(scope["OrganisationId"], organisationId) && scope.ContainsKey("LogPrefix"))), Times.Once);
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_WhenApprovedSubmissionsExist_LetsCallersCacheTheAnswerForAnHour()
    {
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionWithObligationsEntity>>());

        await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        _submissionsController.Response.Headers.CacheControl.ToString().Should().Be("max-age=3600");
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_WhenApprovedSubmissionsExist_LetsCallersCacheTheAnswerForAnHour()
    {
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(It.IsAny<int>(), It.IsAny<Guid>()))
            .ReturnsAsync(_fixture.Create<IList<ApprovedSubmissionWithObligationsEntity>>());

        await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, Guid.NewGuid());

        _submissionsController.Response.Headers.CacheControl.ToString().Should().Be("max-age=3600");
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligationsForOrganisation_WhenNoApprovedSubmissions_LetsCallersCacheTheAnswerForAnHour()
    {
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligationsForOrganisation(It.IsAny<int>(), It.IsAny<Guid>()))
            .ReturnsAsync(new List<ApprovedSubmissionWithObligationsEntity>());

        await _submissionsController.GetApprovedSubmissionsWithObligationsForOrganisation(2025, Guid.NewGuid());

        _submissionsController.Response.Headers.CacheControl.ToString().Should().Be("max-age=3600");
    }

    [TestMethod]
    public async Task GetApprovedSubmissionsWithObligations_WhenItFails_DoesNotLetCallersCacheTheError()
    {
        _mockSubmissionsService
            .Setup(x => x.GetApprovedSubmissionsMycWithObligations(It.IsAny<int>(), It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new TimeoutException("The operation has timed out."));

        await _submissionsController.GetApprovedSubmissionsWithObligations(2025);

        _submissionsController.Response.Headers.CacheControl.Should().BeEmpty();
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenNationId_IsInvalid_Returns_ReturnsValidationProblem()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 20)
                    .With(x => x.PageNumber, 1)
                    .Create();

        var result = await _submissionsController.GetOrganisationRegistrationSubmissions(0, request);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        var resultValidations = properResult?.Value as ValidationProblemDetails;
        resultValidations.Should().NotBeNull();
        resultValidations?.Errors.ContainsKey("NationId").Should().BeTrue();
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenNoSubmissions_CallServiceLayer()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 20)
                    .With(x => x.PageNumber, 1)
                    .Create();

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionSummaries(1, It.IsAny<OrganisationRegistrationFilterRequest>())).Verifiable();

        await _submissionsController.GetOrganisationRegistrationSubmissions(1, request);

        _mockSubmissionsService.Verify(
            x => x.GetOrganisationRegistrationSubmissionSummaries(
                1,
                It.IsAny<OrganisationRegistrationFilterRequest>()
            ),
            Times.Once()
        );
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenSuppliedModelIsInvalid_ReturnsValidationError()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 1)
                    .With(x => x.PageNumber, 1)
                    .Create();

        _submissionsController.ModelState.AddModelError("PageSize", "PageSize is required");
        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionSummaries(1, It.IsAny<OrganisationRegistrationFilterRequest>())).Verifiable();

        var result = await _submissionsController.GetOrganisationRegistrationSubmissions(1, request);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        var resultValidations = properResult?.Value as ValidationProblemDetails;
        resultValidations.Should().NotBeNull();
        resultValidations?.Errors.ContainsKey("PageSize").Should().BeTrue();
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenServiceThrowsTimeout_ReturnsGatewayTimeout()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 1)
                    .With(x => x.PageNumber, 1)
                    .Create();

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionSummaries(1, request)).Throws<TimeoutException>();

        var result = await _submissionsController.GetOrganisationRegistrationSubmissions(1, request);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenServiceThrowsException_Returns500Error()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 1)
                    .With(x => x.PageNumber, 1)
                    .Create();

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionSummaries(1, request)).Throws<Exception>();

        var result = await _submissionsController.GetOrganisationRegistrationSubmissions(1, request);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenServiceReceivesNoResult_WillReturnNoContentResponse()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 1)
                    .With(x => x.PageNumber, 1)
                    .Create();

        PaginatedResponse<OrganisationRegistrationSummaryDto>? innerResult = new PaginatedResponse<OrganisationRegistrationSummaryDto> { Items = [], CurrentPage = 1, PageSize = 1, TotalItems = 0 };

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionSummaries(1, request)).ReturnsAsync(innerResult);
        var result = await _submissionsController.GetOrganisationRegistrationSubmissions(1, request);

        var properResult = result as NoContentResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status204NoContent);
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissions_WhenServiceReceivesResult_WillReturnOK()
    {
        var request = _fixture
                    .Build<OrganisationRegistrationFilterRequest>()
                    .With(x => x.PageSize, 1)
                    .With(x => x.PageNumber, 1)
                    .Create();

        PaginatedResponse<OrganisationRegistrationSummaryDto>? innerResult = new PaginatedResponse<OrganisationRegistrationSummaryDto>
        {
            Items = [
            new()
            {
                SubmissionId = Guid.NewGuid()
            }],
            CurrentPage = 1,
            PageSize = 1,
            TotalItems = 1
        };

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionSummaries(1, request)).ReturnsAsync(innerResult);
        var result = await _submissionsController.GetOrganisationRegistrationSubmissions(1, request);

        var properResult = result as OkObjectResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissionDetails_WhenSubmissionId_IsNull_Returns_ReturnsValidationProblem()
    {
        Guid? request = null;

        var result = await _submissionsController.GetOrganisationRegistrationSubmissionDetails(request);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        var resultValidations = properResult?.Value as ValidationProblemDetails;
        resultValidations.Should().NotBeNull();
        resultValidations?.Errors.ContainsKey("SubmissionId").Should().BeTrue();
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissionDetails_WillCall_ServiceServiceLayer()
    {
        var request = new OrganisationRegistrationDetailRequest { SubmissionId = Guid.NewGuid() };

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionDetails(It.IsAny<OrganisationRegistrationDetailRequest>())).Verifiable();

        await _submissionsController.GetOrganisationRegistrationSubmissionDetails(request.SubmissionId);

        _mockSubmissionsService.Verify(
                    x => x.GetOrganisationRegistrationSubmissionDetails(
                        It.IsAny<OrganisationRegistrationDetailRequest>()
                    ),
                    Times.Once()
                );
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissionDetails_WhenServiceThrowsTimeout_ReturnsGatewayTimeout()
    {
        var request = new OrganisationRegistrationDetailRequest { SubmissionId = Guid.NewGuid() };

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionDetails(It.IsAny<OrganisationRegistrationDetailRequest>())).Throws<TimeoutException>();

        var result = await _submissionsController.GetOrganisationRegistrationSubmissionDetails(request.SubmissionId);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status504GatewayTimeout);
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissionDetails_WhenServiceThrowsException_Returns500Error()
    {
        var request = new OrganisationRegistrationDetailRequest { SubmissionId = Guid.NewGuid() };

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionDetails(It.IsAny<OrganisationRegistrationDetailRequest>())).Throws<Exception>();

        var result = await _submissionsController.GetOrganisationRegistrationSubmissionDetails(request.SubmissionId);

        var properResult = result as ObjectResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status500InternalServerError);
    }

    [TestMethod]
    public async Task GetOrganisationRegistrationSubmissionDetails_WhenServiceReceivesResult_WillReturnOK()
    {
        OrganisationRegistrationDetailsDto? innerResult = new()
        {
            SubmissionId = Guid.NewGuid()
        };
        OrganisationRegistrationDetailRequest request = new()
        {
            SubmissionId = Guid.NewGuid()
        };

        _mockSubmissionsService.Setup(x => x.GetOrganisationRegistrationSubmissionDetails(It.IsAny<OrganisationRegistrationDetailRequest>())).ReturnsAsync(innerResult);
        var result = await _submissionsController.GetOrganisationRegistrationSubmissionDetails(request.SubmissionId);

        var properResult = result as OkObjectResult;
        properResult.Should().NotBeNull();
        properResult?.StatusCode.Should().Be(StatusCodes.Status200OK);
    }

    [TestMethod]
    public async Task POMResubmission_PaycalParameters_ShouldReturnOk_WhenValidSubmissionExists()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        var complianceSchemeId = Guid.NewGuid();
        var expectedResult = new PomResubmissionPaycalParametersDto { MemberCount = 0, Reference = "Ref", ReferenceFieldAvailable = true };

        _mockSubmissionsService
            .Setup(s => s.GetResubmissionPaycalParameters(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(expectedResult);

        // Act
        var result = await _submissionsController.POMResubmission_PaycalParameters(submissionId, complianceSchemeId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().BeOfType<PomResubmissionPaycalParametersDto>();
    }

    [TestMethod]
    public async Task POMResubmission_PaycalParameters_ShouldReturnNoContent_WhenSubmissionNotFound()
    {
        // Arrange
        var submissionId = Guid.NewGuid();

        _mockSubmissionsService
            .Setup(s => s.GetResubmissionPaycalParameters(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(default(PomResubmissionPaycalParametersDto));

        // Act
        var result = await _submissionsController.POMResubmission_PaycalParameters(submissionId, null);

        // Assert
        result.Result.Should().BeOfType<NoContentResult>();
    }

    [TestMethod]
    public async Task POMResubmission_PaycalParameters_ShouldReturnPreconditionFailed_WhenReferenceFieldNotAvailable()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        var complianceSchemeId = Guid.NewGuid();
        var response = new PomResubmissionPaycalParametersDto { ReferenceFieldAvailable = false };

        _mockSubmissionsService
            .Setup(s => s.GetResubmissionPaycalParameters(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(response);

        // Act
        var result = await _submissionsController.POMResubmission_PaycalParameters(submissionId, complianceSchemeId);

        // Assert
        var objectResult = result.Result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status412PreconditionFailed);
        objectResult.Value.Should().Be("Db Schema isn't updated to include PomResubmission ReferenceNumber");
    }

    [TestMethod]
    public async Task POMResubmission_PaycalParameters_ShouldReturnPreconditionRequired_WhenReferenceNotAvailable()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        var complianceSchemeId = Guid.NewGuid();
        var response = new PomResubmissionPaycalParametersDto { ReferenceFieldAvailable = true };

        _mockSubmissionsService
            .Setup(s => s.GetResubmissionPaycalParameters(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(response);

        // Act
        var result = await _submissionsController.POMResubmission_PaycalParameters(submissionId, complianceSchemeId);

        // Assert
        var objectResult = result.Result as ObjectResult;
        objectResult.Should().NotBeNull();
        objectResult!.StatusCode.Should().Be(StatusCodes.Status428PreconditionRequired);
        objectResult.Value.Should().Be("No Reference number found for this submission.  Is Data Syncronised?");
    }

    [TestMethod]
    public async Task POMResubmission_PaycalParameters_ShouldReturnGatewayTimeout_WhenTimeoutOccurs()
    {
        // Arrange
        var submissionId = Guid.NewGuid();

        _mockSubmissionsService
            .Setup(s => s.GetResubmissionPaycalParameters(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new TimeoutException("Operation timed out"));

        // Act
        var result = await _submissionsController.POMResubmission_PaycalParameters(submissionId, null);

        // Assert
        var objectResult = result.Result as ObjectResult;
        objectResult.Should().NotBeNull();
    }


    [TestMethod]
    public async Task POMResubmission_PaycalParameters_ShouldThrow_WhenSqlExceptionOccurrs()
    {
        // Arrange
        var submissionId = Guid.NewGuid();

        _mockSubmissionsService
            .Setup(s => s.GetResubmissionPaycalParameters(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("DB exception"));

        // Act
        var result = await _submissionsController.POMResubmission_PaycalParameters(submissionId, null);

        // Assert
        var objectResult = result.Result as ObjectResult;
        objectResult.Should().NotBeNull();
    }

    [TestMethod]
    public async Task IsCosmosFileSynchronised_Should_Return_Ok_False_When_IsCosmosDataAvailable_Returns_Null()
    {
        // Arrange
        var fileId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync((bool?)null);

        // Act
        var result = await _submissionsController.IsCosmosFileSynchronised(fileId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().Be(false);
    }

    [TestMethod]
    public async Task IsCosmosFileSynchronised_Should_Return_Ok_True_When_IsCosmosDataAvailable_Returns_True()
    {
        // Arrange
        var fileId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync(true);

        // Act
        var result = await _submissionsController.IsCosmosFileSynchronised(fileId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().Be(true);
    }

    [TestMethod]
    public async Task IsCosmosFileSynchronised_Should_Return_Ok_False_When_IsCosmosDataAvailable_Returns_False()
    {
        // Arrange
        var fileId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync(false);

        // Act
        var result = await _submissionsController.IsCosmosFileSynchronised(fileId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().Be(false);
    }

    [TestMethod]
    public async Task IsCosmosFileSynchronised_Should_Return_504_When_IsCosmosDataAvailable_Throws_TimeoutException()
    {
        // Arrange
        var fileId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ThrowsAsync(new TimeoutException("Request timed out"));

        // Act
        var result = await _submissionsController.IsCosmosFileSynchronised(fileId);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(504);
    }

    [TestMethod]
    public async Task IsCosmosFileSynchronised_Should_Return_500_When_IsCosmosDataAvailable_Throws_Exception()
    {
        // Arrange
        var fileId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ThrowsAsync(new Exception("Unexpected error"));

        // Act
        var result = await _submissionsController.IsCosmosFileSynchronised(fileId);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(500);
    }

    [TestMethod]
    public async Task GetActualSubmissionPeriod_Should_Return_Ok_WhenGotActualSubmissionPeriod()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        var submissionPeriod = "July to December 2025";
        var actualSubmissionPeriod = "January to December 2025";

        _mockSubmissionsService
            .Setup(x => x.GetActualSubmissionPeriod(It.IsAny<string>(), It.IsAny<string>()))
            .ReturnsAsync(actualSubmissionPeriod);

        // Act
        var result = await _submissionsController.GetActualSubmissionPeriod(submissionId, submissionPeriod);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().BeOfType<PoMActualSubmissionPeriod>();
    }


    [TestMethod]
    public async Task GetActualSubmissionPeriod_Should_Return_504_When_TimeoutException()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        var submissionPeriod = "July to December 2025";
        _mockSubmissionsService
            .Setup(x => x.GetActualSubmissionPeriod(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new TimeoutException("Request timed out"));

        // Act
        var result = await _submissionsController.GetActualSubmissionPeriod(submissionId, submissionPeriod);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(504);
    }

    [TestMethod]
    public async Task GetActualSubmissionPeriod_Should_Return_500_When_Throws_Exception()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        var submissionPeriod = "July to December 2025";
        _mockSubmissionsService
             .Setup(x => x.GetActualSubmissionPeriod(It.IsAny<string>(), It.IsAny<string>()))
            .ThrowsAsync(new Exception("Unexpected error"));

        // Act
        var result = await _submissionsController.GetActualSubmissionPeriod(submissionId, submissionPeriod);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(500);
    }

    [TestMethod]
    public async Task IsSubmissionSynchronised_Should_Return_Ok_False_When_IsCosmosDataAvailable_Returns_Null()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(It.IsAny<string>(), null))
            .ReturnsAsync((bool?)null);

        // Act
        var result = await _submissionsController.IsSubmissionSynchronised(submissionId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().Be(false);
    }

    [TestMethod]
    public async Task IsSubmissionSynchronised_Should_Return_Ok_True_When_IsCosmosDataAvailable_Returns_True()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(It.IsAny<string>(), null))
            .ReturnsAsync(true);

        // Act
        var result = await _submissionsController.IsSubmissionSynchronised(submissionId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().Be(true);
    }

    [TestMethod]
    public async Task IsSubmissionSynchronised_Should_Return_Ok_False_When_IsCosmosDataAvailable_Returns_False()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(It.IsAny<string>(), null))
            .ReturnsAsync(false);

        // Act
        var result = await _submissionsController.IsSubmissionSynchronised(submissionId);

        // Assert
        result.Result.Should().BeOfType<OkObjectResult>()
            .Which.Value.Should().Be(false);
    }

    [TestMethod]
    public async Task IsSubmissionSynchronised_Should_Return_504_When_IsCosmosDataAvailable_Throws_TimeoutException()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(It.IsAny<string>(), null))
            .ThrowsAsync(new TimeoutException("Request timed out"));

        // Act
        var result = await _submissionsController.IsSubmissionSynchronised(submissionId);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(504);
    }

    [TestMethod]
    public async Task IsSubmissionSynchronised_Should_Return_500_When_IsCosmosDataAvailable_Throws_Exception()
    {
        // Arrange
        var submissionId = Guid.NewGuid();
        _mockSubmissionsService
            .Setup(x => x.IsCosmosDataAvailable(It.IsAny<string>(), null))
            .ThrowsAsync(new Exception("Unexpected error"));

        // Act
        var result = await _submissionsController.IsSubmissionSynchronised(submissionId);

        // Assert
        result.Result.Should().BeOfType<ObjectResult>()
            .Which.StatusCode.Should().Be(500);
    }

    [TestMethod]
    public async Task IsPOMResubmissionSynchronised_ReturnsFalse_WhenIsCosmosDataAvailableIsNull()
    {
        var fileId = Guid.NewGuid();
        _mockSubmissionsService.Setup(s => s.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync((bool?)null);

        var result = await _submissionsController.IsPOMResubmissionSynchronised(fileId);

        Assert.IsInstanceOfType(result.Result, typeof(OkObjectResult));
        Assert.AreEqual(false, ((OkObjectResult)result.Result!).Value);
    }

    [TestMethod]
    public async Task IsPOMResubmissionSynchronised_ReturnsTrue_WhenBothChecksPass()
    {
        var fileId = Guid.NewGuid();
        _mockSubmissionsService.Setup(s => s.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync(true);
        _mockSubmissionsService.Setup(s => s.IsPOMResubmissionDataSynchronised(It.IsAny<string>()))
            .ReturnsAsync(true);

        var result = await _submissionsController.IsPOMResubmissionSynchronised(fileId);

        Assert.IsInstanceOfType(result.Result, typeof(OkObjectResult));
        Assert.AreEqual(true, ((OkObjectResult)result.Result!).Value);
    }

    [TestMethod]
    public async Task IsPOMResubmissionSynchronised_ReturnsFalse_WhenSecondCheckFails()
    {
        var fileId = Guid.NewGuid();
        _mockSubmissionsService.Setup(s => s.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync(true);
        _mockSubmissionsService.Setup(s => s.IsPOMResubmissionDataSynchronised(It.IsAny<string>()))
            .ReturnsAsync(false);

        var result = await _submissionsController.IsPOMResubmissionSynchronised(fileId);

        Assert.IsInstanceOfType(result.Result, typeof(OkObjectResult));
        Assert.AreEqual(false, ((OkObjectResult)result.Result!).Value);
    }

    [TestMethod]
    public async Task IsPOMResubmissionSynchronised_ReturnsFalse_WhenFirstCheckIsFalse()
    {
        var fileId = Guid.NewGuid();
        _mockSubmissionsService.Setup(s => s.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ReturnsAsync(false);

        var result = await _submissionsController.IsPOMResubmissionSynchronised(fileId);

        Assert.IsInstanceOfType(result.Result, typeof(OkObjectResult));
        Assert.AreEqual(false, ((OkObjectResult)result.Result!).Value);
    }

    [TestMethod]
    public async Task IsPOMResubmissionSynchronised_Returns504_WhenTimeoutOccurs()
    {
        var fileId = Guid.NewGuid();
        _mockSubmissionsService.Setup(s => s.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ThrowsAsync(new TimeoutException("Timeout occurred."));

        var result = await _submissionsController.IsPOMResubmissionSynchronised(fileId);

        var statusResult = result.Result as ObjectResult;
        Assert.IsNotNull(statusResult);
        Assert.AreEqual(504, statusResult.StatusCode);
    }

    [TestMethod]
    public async Task IsPOMResubmissionSynchronised_Returns500_WhenUnhandledExceptionOccurs()
    {
        var fileId = Guid.NewGuid();
        _mockSubmissionsService.Setup(s => s.IsCosmosDataAvailable(null, It.IsAny<string>()))
            .ThrowsAsync(new Exception("Unhandled error"));

        var result = await _submissionsController.IsPOMResubmissionSynchronised(fileId);

        var statusResult = result.Result as ObjectResult;
        Assert.IsNotNull(statusResult);
        Assert.AreEqual(500, statusResult.StatusCode);
    }
}
