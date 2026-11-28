using Baladi.CitizenPortal.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
[ApiController]
[Route("api/complaint-assistant")]
public sealed class ComplaintAssistantController : ControllerBase
{
    private readonly IComplaintClassificationService _classification;

    public ComplaintAssistantController(IComplaintClassificationService classification) =>
        _classification = classification;

    [HttpPost("suggest")]
    [IgnoreAntiforgeryToken]
    public async Task<IActionResult> Suggest([FromBody] SuggestRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.Description))
        {
            return BadRequest(new { error = "Description is required." });
        }

        var result = await _classification.ClassifyAsync(request.Description, request.Category, cancellationToken);
        return Ok(result);
    }

    public sealed class SuggestRequest
    {
        public string Description { get; set; } = string.Empty;
        public string? Category { get; set; }
    }
}