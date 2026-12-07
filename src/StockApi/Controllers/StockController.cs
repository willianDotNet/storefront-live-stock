using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using StockApi.Domain;
using StockApi.Services;

namespace StockApi.Controllers;

[ApiController]
[Route("api/stock")]
public class StockController : ControllerBase
{
    private readonly IStockService _stockService;

    public StockController(IStockService stockService)
    {
        _stockService = stockService;
    }

    [HttpGet("stores")]
    public async Task<ActionResult<IReadOnlyList<StoreDto>>> GetStores(CancellationToken ct)
    {
        var stores = await _stockService.GetStoresAsync(ct);
        return Ok(stores);
    }

    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<ProductStockDto>>> GetStocks(
        [FromQuery] string? storeCode,
        [FromQuery] string? search,
        [FromQuery] string? category,
        CancellationToken ct)
    {
        var stocks = await _stockService.GetStocksAsync(storeCode, search, category, ct);
        return Ok(stocks);
    }

    [HttpGet("reservations")]
    public async Task<ActionResult<IReadOnlyList<ReservationDto>>> GetReservations(
        [FromQuery] string? status,
        CancellationToken ct)
    {
        var reservations = await _stockService.GetReservationsAsync(status, ct);
        return Ok(reservations);
    }

    [HttpGet("resync")]
    public async Task<ActionResult<ResyncResponse>> Resync(
        [FromQuery] long sinceSequence = 0,
        CancellationToken ct = default)
    {
        var resync = await _stockService.ResyncAsync(sinceSequence, ct);
        return Ok(resync);
    }

    [HttpPost("reserve")]
    public async Task<ActionResult<ReservationDto>> Reserve(
        [FromBody] ReserveStockRequest request,
        CancellationToken ct)
    {
        try
        {
            var reservation = await _stockService.ReserveAsync(request, ct);
            return CreatedAtAction(nameof(GetReservations), new { status = "Active" }, reservation);
        }
        catch (InsufficientStockException ex)
        {
            return Conflict(new { error = ex.Message, ex.Sku, ex.StoreCode, ex.Available, ex.Requested });
        }
        catch (DbUpdateConcurrencyException)
        {
            return Conflict(new { error = "Conflito de concorrência ao reservar estoque. Tente novamente." });
        }
        catch (StockNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }

    [HttpPost("reservations/{id:guid}/confirm")]
    public async Task<ActionResult<ReservationDto>> Confirm(Guid id, CancellationToken ct)
    {
        try
        {
            var result = await _stockService.ConfirmReservationAsync(id, ct);
            return Ok(result);
        }
        catch (InvalidReservationStateException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (StockNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [HttpPost("reservations/{id:guid}/release")]
    public async Task<ActionResult<ReservationDto>> Release(Guid id, CancellationToken ct)
    {
        try
        {
            var result = await _stockService.ReleaseReservationAsync(id, ct);
            return Ok(result);
        }
        catch (InvalidReservationStateException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (StockNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
    }

    [HttpPost("replenish")]
    public async Task<ActionResult<ProductStockDto>> Replenish(
        [FromBody] ReplenishStockRequest request,
        CancellationToken ct)
    {
        try
        {
            var updated = await _stockService.ReplenishAsync(request, ct);
            return Ok(updated);
        }
        catch (InsufficientStockException ex)
        {
            return Conflict(new { error = ex.Message });
        }
        catch (StockNotFoundException ex)
        {
            return NotFound(new { error = ex.Message });
        }
        catch (ArgumentOutOfRangeException ex)
        {
            return BadRequest(new { error = ex.Message });
        }
    }
}
