using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using tm_graph_src.Binders;
using tm_graph_src.Exceptions;
using tm_graph_src.Extensions;

namespace tm_graph_src.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ConnectionsController(AppDbContext appDbContext) : Controller
{
    
    
    [HttpPost]
    public async Task<IActionResult> CreateConnection([FromBody] CreateConnection createConnection, [CurrentUser] User user)
    {
        if (createConnection.from == createConnection.to)
            throw new BadRequestException("You can't connect a record to itself");
        await using var transaction =  await appDbContext.Database.BeginTransactionAsync();
        var from = await appDbContext.Records.FindAsync(createConnection.from);
        var to = await appDbContext.Records.FindAsync(createConnection.to);
        if (from is null || to is null) throw new NotFoundException();
        if (!user.IsOwner(from) || !user.IsOwner(to)) throw new ForbiddenException();
        if (from.ParentId != to.ParentId) throw new BadRequestException("Connecting records must have the same parent");
        if (await appDbContext.Connections.AnyAsync(c => c.FromId == from.Id && c.ToId == to.Id))
            throw new ConflictException("Connection already exists");
        var connection = new Connection()
        {
            FromId = from.Id,
            ToId = to.Id
        };
        await appDbContext.Connections.AddAsync(connection);
        await appDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return Created();
    }

    [HttpGet("from/{recordId}")]
    public async Task<IActionResult> GetConnectionsFrom(string recordId, [CurrentUser] User user)
    {
        await EnsureRecordAccess(recordId, user);
        return Ok(
            await appDbContext.Connections
                .Where(c => c.FromId == recordId)
                .ProjectToPublic()
                .ToListAsync()
        );
    }

    [HttpGet("to/{recordId}")]
    public async Task<IActionResult> GetConnectionsTo(string recordId, [CurrentUser] User user)
    {
        await EnsureRecordAccess(recordId, user);
        return Ok(
            await appDbContext.Connections
                .Where(c => c.ToId == recordId)
                .ProjectToPublic()
                .ToListAsync()
        );
    }


    [HttpGet("children-of/{parentId}")]
    public async Task<IActionResult> GetChildrenConnections(string parentId, [CurrentUser] User user)
    {
        await EnsureRecordAccess(parentId, user);
        var query =
            from child in appDbContext.Records
            join connection in appDbContext.Connections
                on child.Id equals connection.FromId
            where child.ParentId == parentId
            select connection;
        var connections = await query
            .Include(c => c.From)
            .Include(c => c.To)
            .ToListAsync();
        if (!connections.All(c => TryEnsureRecordAccess(c.To, user) && TryEnsureRecordAccess(c.From, user))) throw new ForbiddenException();
        return Ok(connections.Select(c => new PublicConnection(c.Id, c.FromId, c.ToId)));
    }

    [HttpDelete("{connectionId}")]
    public async Task<IActionResult> DeleteConnection(string connectionId, [CurrentUser] User user)
    {   
        await using var transaction =  await appDbContext.Database.BeginTransactionAsync();
        var connection = await appDbContext.Connections
            .Include(c => c.From)
            .Include(c => c.To)
            .FirstOrDefaultAsync(c => c.Id == connectionId);
        if (connection is null) throw new NotFoundException();
        if (!user.IsOwner(connection.From) || !user.IsOwner(connection.To)) throw new ForbiddenException();
        appDbContext.Connections.Remove(connection);
        await appDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }

    private async Task EnsureRecordAccess(string recordId, User user)
    {
        var record = await appDbContext.Records.FindAsync(recordId);
        EnsureRecordAccess(record, user);
    }

    private static void EnsureRecordAccess(Record? record, User user)
    {
        if (record is null) throw new NotFoundException();
        if (!user.IsOwner(record)) throw new ForbiddenException();
    }

    private async Task<bool> TryEnsureRecordAccess(string recordId, User user)
    {
        var record = await appDbContext.Records.FindAsync(recordId);
        return TryEnsureRecordAccess(record, user);
    }

    private static bool TryEnsureRecordAccess(Record? record, User user)
        => record is not null && user.IsOwner(record);
    
    
}


public record CreateConnection(string from, string to);

public record PublicConnection(string connectionId, string from, string to);