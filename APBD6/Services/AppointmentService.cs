using APBD6.DTOs;
using APBD6.Exceptions;
using Microsoft.Data.SqlClient;

namespace APBD6.Services;

public class AppointmentService(IConfiguration configuration) : IAppointmentService
{
    private readonly string connectionString = configuration.GetConnectionString("DefaultConnection")
        ?? throw new InvalidOperationException("No connection string");
    
    
    public async Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientLastName)
    {
        var result = new List<AppointmentListDto>();
        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand();
        
        await connection.OpenAsync();
         
        command.Connection = connection;
        command.CommandText = """
                              select a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, p.FirstName + N' ' + p.LastName, p.Email
                              From Appointments a
                                       join Patients p on p.IdPatient = a.IdPatient
                              where (@Status is null or @Status = a.Status)
                                and (@PatientLastName is null or p.LastName = @PatientLastName)
                              order by a.AppointmentDate;
                              """;
        command.Parameters.AddWithValue("@Status", string.IsNullOrEmpty(status) ? DBNull.Value : status);
        command.Parameters.AddWithValue("@PatientLastName", string.IsNullOrEmpty(patientLastName) ? DBNull.Value : patientLastName);
         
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
                PatientEmail = reader.IsDBNull(5) ? null : reader.GetString(5)
            });
        }
        return result;
    }

    public async Task<AppointmentDetailsDto> GetByIdAsync(int idAppointment)
    {
        AppointmentDetailsDto? result = null; ;
        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand();
        
        await connection.OpenAsync();
         
        command.Connection = connection;
        command.CommandText = """
                              select a.IdAppointment, a.AppointmentDate, a.Status, a.Reason, a.InternalNotes, a.CreatedAt,
                                     p.IdPatient, p.FirstName + N' ' + p.LastName, p.Email, p.PhoneNumber,
                                     d.IdDoctor, d.FirstName + N' ' + d.LastName, d.LicenseNumber, ss.Name
                              From Appointments a
                                  left join Patients p on p.IdPatient = a.IdPatient
                                  left join Doctors d on a.IdDoctor = d.IdDoctor
                                  left join Specializations ss on ss.IdSpecialization = d.IdSpecialization
                              where a.IdAppointment = @IdAppointment
                              """;
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);
        await using var reader = await command.ExecuteReaderAsync();
        if (!await reader.ReadAsync())
            return null;

        result = new AppointmentDetailsDto
        {
            IdAppointment = reader.GetInt32(0),
            AppointmentDate = reader.GetDateTime(1),
            Status = reader.GetString(2),
            Reason = reader.GetString(3),
            InternalNotes = reader.IsDBNull(4) ? null : reader.GetString(4),
            CreatedAt = reader.GetDateTime(5),
            IdPatient = reader.GetInt32(6),
            PatientFullName = reader.GetString(7),
            PatientEmail = reader.IsDBNull(8) ? null : reader.GetString(8),
            PatientPhone = reader.IsDBNull(9) ? null : reader.GetString(9),
            IdDoctor = reader.GetInt32(10),
            DoctorFullName = reader.GetString(11),
            LicenseNumber = reader.GetString(12),
            Specialization = reader.GetString(13),
        };
        return result;
    }

    public async Task<int> CreateAsync(CreateAppointmentRequestDto dto)
    {

        if (string.IsNullOrEmpty(dto.Reason))
            throw new BadRequestException("Reason cannot be null or empty");
        if (dto.Reason.Length > 250)
            throw new BadRequestException("Reason cannot be longer than 250 characters");
        if (dto.AppointmentDate <= DateTime.UtcNow)
            throw new BadRequestException("AppointmentDate must be in the future");
        
        
        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand();
        
        await connection.OpenAsync();
        command.Connection = connection;
        
        command.CommandText = """
                              select IsActive from Patients where IdPatient = @IdPatient
                              """;
        command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        var patientExist = await command.ExecuteScalarAsync();
        if (patientExist is null)
            throw new NotFoundException("Patient not found");
        if ((bool)patientExist == false)
            throw new BadRequestException("Patient not active");
        
        command.Parameters.Clear();
        
        command.CommandText = """
                              select isActive from Doctors where IdDoctor = @IdDoctor
                              """;
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        var doctorExist = await command.ExecuteScalarAsync();
        if (doctorExist is null)
            throw new NotFoundException("Doctor not found");
        if ((bool)doctorExist == false)
            throw new BadRequestException("Doctor not active");
        
        command.Parameters.Clear();

        command.CommandText = """
                              select count(1) from Appointments
                              where IdDoctor = @IdDoctor
                              and AppointmentDate = @AppointmentDate
                              and Status = N'Scheduled'
                              """;
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        
        var count = (int) await command.ExecuteScalarAsync();
        if (count > 0)
            throw new ConflictException("Doctor has appointment at that time");
        command.Parameters.Clear();

        await using var transaction = connection.BeginTransaction();
        command.Transaction = (SqlTransaction)transaction;
        
        try
        {
            command.CommandText = """
                                  insert into Appointments(IdPatient, IdDoctor, AppointmentDate, Status, Reason)
                                  output inserted.IdAppointment
                                  values (@IdPatient, @IdDoctor, @AppointmentDate, N'Scheduled', @Reason)
                                  """;
            command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
            command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
            command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
            command.Parameters.AddWithValue("@Reason", dto.Reason);
            
            var id = (int)await command.ExecuteScalarAsync()!;
            
            await transaction.CommitAsync();
            return id;
        }
        catch (Exception e)
        {
            await transaction.RollbackAsync();
            throw;
        }
    }

    public async Task UpdateAsync(int idAppointment, UpdateAppointmentRequestDto dto)
    {
        if (string.IsNullOrEmpty(dto.Reason))
            throw new BadRequestException("Reason cannot be null or empty");
        if (dto.Reason.Length > 250)
            throw new BadRequestException("Reason cannot be longer than 250 characters");
        
        var allowedStatuses = new[] {"Scheduled", "Completed", "Cancelled"};
        if (!allowedStatuses.Contains(dto.Status))
            throw new BadRequestException("Appointment status is not valid");
        
        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand();
        
        await connection.OpenAsync();
        command.Connection = connection;
        
        command.CommandText = """
                              select IsActive from Patients where IdPatient = @IdPatient
                              """;
        command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        var patientExist = await command.ExecuteScalarAsync();
        if (patientExist is null)
            throw new NotFoundException("Patient not found");
        if ((bool)patientExist == false)
            throw new BadRequestException("Patient not active");
        
        command.Parameters.Clear();
        
        command.CommandText = """
                              select isActive from Doctors where IdDoctor = @IdDoctor
                              """;
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        var doctorExist = await command.ExecuteScalarAsync();
        if (doctorExist is null)
            throw new NotFoundException("Doctor not found");
        if ((bool)doctorExist == false)
            throw new BadRequestException("Doctor not active");
        
        command.Parameters.Clear();

        command.CommandText = """
                              select count(1) from Appointments
                              where IdDoctor = @IdDoctor
                              and AppointmentDate = @AppointmentDate
                              and Status = N'Scheduled'
                              and IdAppointment <> @IdAppointment
                              """;
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);
        
        var count = (int) await command.ExecuteScalarAsync();
        if (count > 0)
            throw new ConflictException("Doctor has appointment at that time");
        command.Parameters.Clear();
        
        command.CommandText = """
                              select Status from Appointments where IdAppointment = @IdAppointment
                              """;
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        var status = (string?)await command.ExecuteScalarAsync();
        if (status is null)
            throw new NotFoundException("Appointment not found");

        if (status == "Completed")
            throw new ConflictException("Cannot delete completed appointment");
        
        command.Parameters.Clear();

        command.CommandText = """
                              update Appointments
                              set IdPatient = @IdPatient,
                                  IdDoctor = @IdDoctor,
                                  AppointmentDate = @AppointmentDate,
                                  Status = @Status,
                                  Reason = @Reason,
                                  InternalNotes = @InternalNotes
                              where IdAppointment = @IdAppointment
                              """;
        command.Parameters.AddWithValue("@IdPatient", dto.IdPatient);
        command.Parameters.AddWithValue("@IdDoctor", dto.IdDoctor);
        command.Parameters.AddWithValue("@AppointmentDate", dto.AppointmentDate);
        command.Parameters.AddWithValue("@Status", dto.Status);
        command.Parameters.AddWithValue("@Reason", dto.Reason);
        command.Parameters.AddWithValue("@InternalNotes", dto.InternalNotes);
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        await command.ExecuteNonQueryAsync();
    }

    public async Task DeleteAsync(int idAppointment)
    {
        await using var connection = new SqlConnection(connectionString);
        await using var command = new SqlCommand();
        
        await connection.OpenAsync();
        command.Connection = connection;
        
        command.CommandText = """
                              select Status from Appointments where IdAppointment = @IdAppointment
                              """;
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);

        var status = (string?)await command.ExecuteScalarAsync();
        if (status is null)
            throw new NotFoundException("Appointment not found");

        if (status == "Completed")
            throw new ConflictException("Cannot delete completed appointment");
        
        command.Parameters.Clear();

        command.CommandText = """
                              delete from Appointments where IdAppointment = @IdAppointment
                              """;
        command.Parameters.AddWithValue("@IdAppointment", idAppointment);
        
        await command.ExecuteNonQueryAsync();
    }
}