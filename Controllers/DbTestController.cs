using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

[ApiController]
[Route("api/test")]
public class DbTestController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public DbTestController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    [HttpGet]
    public async Task<IActionResult> Test()
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection");

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        await using var command = new SqlCommand("SELECT 1", connection);
        var result = await command.ExecuteScalarAsync();

        return Ok(new { success = true, db = result });
    }
}