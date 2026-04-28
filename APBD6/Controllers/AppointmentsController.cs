using APBD6.DTOs;
using APBD6.Exceptions;
using APBD6.Services;
using Microsoft.AspNetCore.Mvc;

namespace APBD6.Controllers;

[ApiController]
[Route("api/appointments")]
public class AppointmentsController (IAppointmentService service) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] string? status,
        [FromQuery] string? patientName)
    {
        var list = await service.GetAllAsync(status, patientName);
        return Ok(list);
    }

    [HttpGet("{idAppointment:int}")]
    public async Task<IActionResult> GetByIdAsync(int idAppointment)
    {
        var dto = await service.GetByIdAsync(idAppointment);
        if (dto is null)
            return NotFound(new ErrorResponseDto
            {
                Message = $"Appointment with id={idAppointment} does not exist."
            });
        return Ok(dto);
    }

    [HttpPost]
    public async Task<IActionResult> CreateAsync([FromBody] CreateAppointmentRequestDto dto)
    {
        try
        {
            var newId = await service.CreateAsync(dto);
            return Created($"/api/appointments/{newId}", dto);
        }
        catch (BadRequestException e)
        {
            return BadRequest(new ErrorResponseDto { Message = e.Message });
        }
        catch (NotFoundException e)
        {
            return NotFound(new ErrorResponseDto { Message = e.Message });
        }
        catch (ConflictException e)
        {
            return Conflict(new ErrorResponseDto { Message = e.Message });
        }
    }

    [HttpPut("{idAppointment:int}")]
    public async Task<IActionResult> UpdateAsync([FromRoute] int idAppointment,
        [FromBody] UpdateAppointmentRequestDto dto)
    {
        try
        {
            await service.UpdateAsync(idAppointment, dto);
            return Ok(new { message = "Appointment updated" });
        }
        catch (BadRequestException e)
        {
            return BadRequest(new ErrorResponseDto { Message = e.Message });
        }
        catch (NotFoundException e)
        {
            return NotFound(new ErrorResponseDto { Message = e.Message });
        }
        catch (ConflictException e)
        {
            return Conflict(new ErrorResponseDto { Message = e.Message });
        }
    }

    [HttpDelete("{idAppointment:int}")]
    public async Task<IActionResult> DeleteAsync([FromRoute] int idAppointment)
    {
        try
        {
            await service.DeleteAsync(idAppointment);
            return NoContent();
        }
        catch (NotFoundException e)
        {
            return NotFound(new ErrorResponseDto { Message = e.Message });
        }
        catch (ConflictException e)
        {
            return Conflict(new ErrorResponseDto { Message = e.Message });
        }
    }
}