using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using System.Data;
using ClinicApi.DTOs;

namespace ClinicApi.Controllers;

[ApiController]
[Route("api/appointments")]
public class AppointmentsController : ControllerBase
{
    private readonly IConfiguration _configuration;

    public AppointmentsController(IConfiguration configuration)
    {
        _configuration = configuration;
    }

    // =========================
    // GET LIST + FILTERS
    // =========================
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status,
        [FromQuery] string? patientLastName)
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection");

        var result = new List<AppointmentListDto>();

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        var query = @"
            SELECT a.IdAppointment,
                   a.AppointmentDate,
                   a.Status,
                   a.Reason,
                   p.FirstName + ' ' + p.LastName,
                   p.Email
            FROM Appointments a
            JOIN Patients p ON p.IdPatient = a.IdPatient
            WHERE (@Status IS NULL OR a.Status = @Status)
              AND (@PatientLastName IS NULL OR p.LastName = @PatientLastName)
            ORDER BY a.AppointmentDate;
        ";

        await using var command = new SqlCommand(query, connection);

        command.Parameters.Add("@Status", SqlDbType.NVarChar).Value =
            (object?)status ?? DBNull.Value;

        command.Parameters.Add("@PatientLastName", SqlDbType.NVarChar).Value =
            (object?)patientLastName ?? DBNull.Value;

        await using var reader = await command.ExecuteReaderAsync();

        while (await reader.ReadAsync())
        {
            result.Add(new AppointmentListDto
            {
                IdAppointment = reader.GetInt32(0),
                AppointmentDate = reader.GetDateTime(1),
                Status = reader.GetString(2),
                Reason = reader.GetString(3),
                PatientFullName = reader.GetString(4),
                PatientEmail = reader.GetString(5)
            });
        }

        return Ok(result);
    }

    // =========================
    // GET BY ID
    // =========================
    [HttpGet("{id}")]
    public async Task<IActionResult> GetById(int id)
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection");

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        var query = @"
            SELECT a.IdAppointment,
                   a.AppointmentDate,
                   a.Status,
                   a.Reason,
                   p.FirstName + ' ' + p.LastName,
                   p.Email,
                   p.PhoneNumber,
                   d.FirstName + ' ' + d.LastName,
                   s.Name
            FROM Appointments a
            JOIN Patients p ON p.IdPatient = a.IdPatient
            JOIN Doctors d ON d.IdDoctor = a.IdDoctor
            JOIN Specializations s ON s.IdSpecialization = d.IdSpecialization
            WHERE a.IdAppointment = @Id;
        ";

        await using var command = new SqlCommand(query, connection);
        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;

        await using var reader = await command.ExecuteReaderAsync();

        if (!await reader.ReadAsync())
            return NotFound();

        var result = new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(0),
            AppointmentDate = reader.GetDateTime(1),
            Status = reader.GetString(2),
            Reason = reader.GetString(3),
            PatientFullName = reader.GetString(4),
            PatientEmail = reader.GetString(5),
            PatientPhone = reader.GetString(6),
            DoctorFullName = reader.GetString(7),
            Specialization = reader.GetString(8)
        };

        return Ok(result);
    }

    // =========================
    // POST
    // =========================
    [HttpPost]
    public async Task<IActionResult> Create(CreateAppointmentRequestDto dto)
    {
        if (dto.AppointmentDate < DateTime.Now)
            return BadRequest("Past date not allowed");

        var connStr = _configuration.GetConnectionString("DefaultConnection");

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        // check doctor conflict
        var conflictQuery = @"
            SELECT COUNT(*)
            FROM Appointments
            WHERE IdDoctor = @IdDoctor
              AND AppointmentDate = @Date;
        ";

        await using (var checkCmd = new SqlCommand(conflictQuery, connection))
        {
            checkCmd.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
            checkCmd.Parameters.Add("@Date", SqlDbType.DateTime).Value = dto.AppointmentDate;

            var exists = (int)await checkCmd.ExecuteScalarAsync();

            if (exists > 0)
                return Conflict("Doctor already has appointment at this time");
        }

        var query = @"
            INSERT INTO Appointments (IdPatient, IdDoctor, AppointmentDate, Reason, Status)
            VALUES (@IdPatient, @IdDoctor, @Date, @Reason, 'Scheduled');
        ";

        await using var command = new SqlCommand(query, connection);

        command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = dto.IdPatient;
        command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
        command.Parameters.Add("@Date", SqlDbType.DateTime).Value = dto.AppointmentDate;
        command.Parameters.Add("@Reason", SqlDbType.NVarChar).Value = dto.Reason;

        await command.ExecuteNonQueryAsync();

        return StatusCode(201);
    }

    // =========================
    // PUT
    // =========================
    [HttpPut("{id}")]
    public async Task<IActionResult> Update(int id, CreateAppointmentRequestDto dto)
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection");

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        var checkCmd = new SqlCommand(
            "SELECT Status FROM Appointments WHERE IdAppointment = @Id",
            connection);

        checkCmd.Parameters.Add("@Id", SqlDbType.Int).Value = id;

        var statusObj = await checkCmd.ExecuteScalarAsync();

        if (statusObj == null)
            return NotFound();

        if (statusObj.ToString() == "Completed")
            return Conflict("Cannot update completed appointment");

        var query = @"
            UPDATE Appointments
            SET IdPatient = @IdPatient,
                IdDoctor = @IdDoctor,
                AppointmentDate = @Date,
                Reason = @Reason
            WHERE IdAppointment = @Id;
        ";

        await using var command = new SqlCommand(query, connection);

        command.Parameters.Add("@Id", SqlDbType.Int).Value = id;
        command.Parameters.Add("@IdPatient", SqlDbType.Int).Value = dto.IdPatient;
        command.Parameters.Add("@IdDoctor", SqlDbType.Int).Value = dto.IdDoctor;
        command.Parameters.Add("@Date", SqlDbType.DateTime).Value = dto.AppointmentDate;
        command.Parameters.Add("@Reason", SqlDbType.NVarChar).Value = dto.Reason;

        await command.ExecuteNonQueryAsync();

        return NoContent();
    }

    // =========================
    // DELETE
    // =========================
    [HttpDelete("{id}")]
    public async Task<IActionResult> Delete(int id)
    {
        var connStr = _configuration.GetConnectionString("DefaultConnection");

        await using var connection = new SqlConnection(connStr);
        await connection.OpenAsync();

        var checkCmd = new SqlCommand(
            "SELECT Status FROM Appointments WHERE IdAppointment = @Id",
            connection);

        checkCmd.Parameters.Add("@Id", SqlDbType.Int).Value = id;

        var statusObj = await checkCmd.ExecuteScalarAsync();

        if (statusObj == null)
            return NotFound();

        if (statusObj.ToString() == "Completed")
            return Conflict("Cannot delete completed appointment");

        var deleteCmd = new SqlCommand(
            "DELETE FROM Appointments WHERE IdAppointment = @Id",
            connection);

        deleteCmd.Parameters.Add("@Id", SqlDbType.Int).Value = id;

        await deleteCmd.ExecuteNonQueryAsync();

        return NoContent();
    }
}