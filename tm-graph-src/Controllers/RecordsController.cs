using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using tm_graph_src.Binders;
using tm_graph_src.Exceptions;
using tm_graph_src.Extensions;

namespace tm_graph_src.Controllers;

[Route("api/[controller]")]
[ApiController]
[Authorize]
public class RecordsController(AppDbContext appDbContext) : ControllerBase
{
    [HttpGet]
    public async Task<IActionResult> GetRecords([CurrentUser] User user)
    {
        return Ok(
            await OwnedRecords(user.Id)
                .OrderBy(r => r.Name)
                .ProjectToPublic()
                .ToListAsync()
        );
    }

    [HttpGet("{id}")]
    public async Task<IActionResult> GetRecord([CurrentUser] User user, string id)
    {
        var record = await OwnedRecords(user.Id)
            .Where(r => r.Id == id)
            .ProjectToPublic()
            .FirstOrDefaultAsync();
        if (record == null) throw new NotFoundException("Record does not exist");
        return Ok(record);
    }
    
    [HttpGet("{id}/children")]
    public async Task<IActionResult> GetChildrenIds([CurrentUser] User user, string id)
    {
        await EnsureRecordExists(user.Id, id);
        var ids = await OwnedRecords(user.Id)
            .Where(r => r.ParentId == id)
            .OrderBy(r => r.Name)
            .Select(r => r.Id)
            .ToListAsync();
        return Ok(ids);
    }

    [HttpPut("{id}")]
    public async Task<IActionResult> PutRecord(string id, CreateRecord record, [CurrentUser] User user)
    {
        var entryRecord = await OwnedRecords(user.Id).FirstOrDefaultAsync(r => r.Id == id);
        if (entryRecord is null) throw new NotFoundException("Record does not exist");

        await EnsureParent(user.Id, record.ParentId);
        await EnsureNoCycle(user.Id, id, record.ParentId);

        var parentChanged = entryRecord.ParentId != record.ParentId;
        entryRecord.Name = record.Name;
        entryRecord.Description = record.Description;
        entryRecord.ParentId = record.ParentId;

        if (!parentChanged)
        {
            await appDbContext.SaveChangesAsync();
            return NoContent();
        }

        await using var transaction = await appDbContext.Database.BeginTransactionAsync();
        await appDbContext.Connections
            .Where(c => c.FromId == id || c.ToId == id)
            .ExecuteDeleteAsync();
        await appDbContext.SaveChangesAsync();
        await transaction.CommitAsync();
        return NoContent();
    }

    [HttpPost]
    public async Task<IActionResult> PostRecord(CreateRecord createRecord, [CurrentUser] User user)
    {
        await EnsureParent(user.Id, createRecord.ParentId);
        var record = new Record
        {
            UserId = user.Id,
            Name = createRecord.Name,
            Description = createRecord.Description,
            ParentId = createRecord.ParentId
        };
        appDbContext.Records.Add(record);
        await appDbContext.SaveChangesAsync();

        return CreatedAtAction(
            nameof(GetRecord),
            new { id = record.Id },
            new PublicRecord(record.Id, record.Name, record.ParentId, record.Description));
    }

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteRecord([CurrentUser] User user, string id)
    {
        var record = await OwnedRecords(user.Id).FirstOrDefaultAsync(r => r.Id == id);
        if (record == null) throw new NotFoundException("Record does not exist");

        appDbContext.Records.Remove(record);
        await appDbContext.SaveChangesAsync();

        return NoContent();
    }

    private IQueryable<Record> OwnedRecords(string userId) =>
        appDbContext.Records.Where(r => r.UserId == userId);

    private async Task EnsureRecordExists(string userId, string id)
    {
        if (!await OwnedRecords(userId).AnyAsync(r => r.Id == id))
            throw new NotFoundException("Record does not exist");
    }

    private async Task EnsureParent(string userId, string? parentId)
    {
        if (parentId is null) return;
        if (!await OwnedRecords(userId).AnyAsync(r => r.Id == parentId))
            throw new BadRequestException("Parent record does not exist");
    }

    private async Task EnsureNoCycle(string userId, string recordId, string? parentId)
    {
        if (parentId is null) return;
        if (parentId == recordId) throw new BadRequestException("Record cannot be its own parent");

        var visited = new HashSet<string>();
        var current = parentId;
        while (current is not null)
        {
            if (current == recordId)
                throw new BadRequestException("Record cannot be moved under its own descendant");
            if (!visited.Add(current))
                throw new BadRequestException("Record hierarchy contains a cycle");

            current = await OwnedRecords(userId)
                .Where(r => r.Id == current)
                .Select(r => r.ParentId)
                .FirstOrDefaultAsync();
        }
    }
}

public record PublicRecord(string Id, string Name, string? ParentId, string? Description);

public record CreateRecord(
    [Required]
    [MaxLength(128)]
    string Name,
    string? ParentId,
    [MaxLength(1024)]
    string? Description);
