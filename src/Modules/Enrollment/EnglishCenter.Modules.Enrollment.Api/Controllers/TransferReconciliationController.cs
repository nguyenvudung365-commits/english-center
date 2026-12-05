using EnglishCenter.BuildingBlocks.Security;
using EnglishCenter.Modules.Enrollment.Application.Registrations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EnglishCenter.Modules.Enrollment.Api.Controllers;

[ApiController, Route("api/enrollment/enrollments/{id:guid}/transfer-reconciliation")]
[Authorize(Roles = Roles.AccountManagers), EnrollmentErrors]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
public sealed class TransferReconciliationController(TransferReconciliation query) : ControllerBase
{
    [HttpGet]
    public Task<TransferReconciliationResponse> Get(Guid id, CancellationToken ct) => query.GetAsync(id, ct);
}
