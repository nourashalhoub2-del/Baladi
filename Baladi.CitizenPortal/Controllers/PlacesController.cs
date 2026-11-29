using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace Baladi.CitizenPortal.Controllers;

[Authorize]
[ApiController]
[Route("api/places")]
public sealed class PlacesController : ControllerBase
{
    private readonly IHttpClientFactory _httpClientFactory;

    public PlacesController(IHttpClientFactory httpClientFactory) => _httpClientFactory = httpClientFactory;

    [HttpGet("search")]
    public async Task<IActionResult> Search(string? q, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2)
        {
            return Ok(Array.Empty<object>());
        }

        var url = "https://nominatim.openstreetmap.org/search?format=jsonv2&limit=5&q="
                  + Uri.EscapeDataString(q.Trim());
        return await ProxyAsync(url, cancellationToken);
    }

    [HttpGet("reverse")]
    public async Task<IActionResult> Reverse(double lat, double lon, CancellationToken cancellationToken)
    {
        if (lat is < -90 or > 90 || lon is < -180 or > 180)
        {
            return BadRequest(new { error = "Location is outside the valid range." });
        }

        var url = $"https://nominatim.openstreetmap.org/reverse?format=jsonv2&lat={lat.ToString(System.Globalization.CultureInfo.InvariantCulture)}&lon={lon.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        return await ProxyAsync(url, cancellationToken);
    }

    private async Task<IActionResult> ProxyAsync(string url, CancellationToken cancellationToken)
    {
        try
        {
            var client = _httpClientFactory.CreateClient("nominatim");
            using var response = await client.GetAsync(url, cancellationToken);
            var body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                return StatusCode((int)response.StatusCode, new { error = "Place lookup is unavailable right now." });
            }

            return Content(body, "application/json");
        }
        catch (HttpRequestException)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Place lookup is unavailable right now." });
        }
        catch (TaskCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { error = "Place lookup timed out." });
        }
    }
}