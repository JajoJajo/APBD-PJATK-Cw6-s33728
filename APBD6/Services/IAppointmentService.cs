using APBD6.DTOs;

namespace APBD6.Services;

public interface IAppointmentService
{
    Task<IEnumerable<AppointmentListDto>> GetAllAsync(string? status, string? patientLastName);
    Task<AppointmentDetailsDto> GetByIdAsync(int idAppointment);
    Task<int> CreateAsync(CreateAppointmentRequestDto dto);
    Task UpdateAsync(int idAppointment, UpdateAppointmentRequestDto dto);
    Task DeleteAsync(int idAppointment);
}