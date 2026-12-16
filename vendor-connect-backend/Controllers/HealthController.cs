using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using VendorConnect.Api.Data;

namespace VendorConnect.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
public class HealthController(VendorConnectDbContext dbContext) : ControllerBase
{
    /// <summary>
    /// Returns the health status of the Vendor Connect API and its database connection.
    /// </summary>
    [HttpGet]
    public async Task<IActionResult> Get(CancellationToken cancellationToken)
    {
        bool dbConnected;
        string? dbError = null;

        try
        {
            await dbContext.Database.ExecuteSqlRawAsync("SELECT 1", cancellationToken);
            dbConnected = true;
        }
        catch (Exception ex)
        {
            dbConnected = false;
            dbError = ex.Message;
        }

        return Ok(new
        {
            service = "VendorConnect.Api",
            status = dbConnected ? "Healthy" : "Degraded",
            database = new
            {
                connected = dbConnected,
                error = dbError
            },
            timestampUtc = DateTime.UtcNow
        });
    }
}
