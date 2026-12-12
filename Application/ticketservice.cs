using Microsoft.EntityFrameworkCore;
using sysmon.Data;
using sysmon.Domain;
using sysmon.Inputs;

namespace sysmon.Application;

public class TicketService
{
    private readonly AppDbContext _objDbContext;

    public TicketService(AppDbContext objDbContext)
    {
        _objDbContext = objDbContext;
    }

    public async Task<List<SupportTicket>> GetTicketsAsync(TicketStatus? eStatusFilter = null)
    {
        IQueryable<SupportTicket> lstQuery = _objDbContext.lstSupportTickets
            .AsNoTracking()
            .Include(x => x.objServerNode)
            .Include(x => x.objCreatedByUser)
            .Include(x => x.objAssignedToUser);

        if (eStatusFilter.HasValue)
        {
            lstQuery = lstQuery.Where(x => x.eStatus == eStatusFilter.Value);
        }

        return await lstQuery
            .OrderByDescending(x => x.dtCreatedAtUtc)
            .ToListAsync();
    }

    public async Task<SupportTicket> CreateTicketAsync(CreateTicketInput objInput, int iCreatedByUserID)
    {
        bool bNodeExists = await _objDbContext.lstServerNodes
            .AnyAsync(x => x.iID == objInput.iServerNodeID);

        if (!bNodeExists)
        {
            throw new InvalidOperationException("Selected server node does not exist.");
        }

        SupportTicket objTicket = new SupportTicket
        {
            eType = objInput.eType,
            sTitle = objInput.sTitle.Trim(),
            sDescription = objInput.sDescription.Trim(),
            eSeverity = objInput.eSeverity,
            eStatus = TicketStatus.Open,
            iServerNodeID = objInput.iServerNodeID,
            iCreatedByUserID = iCreatedByUserID,
            iAssignedToUserID = objInput.iAssignedToUserID,
            dtCreatedAtUtc = DateTime.UtcNow
        };

        AuditLog objAudit = new AuditLog
        {
            iServerNodeID = objTicket.iServerNodeID,
            eEventType = AuditEventType.TicketCreated,
            iPerformedByUserID = iCreatedByUserID,
            dtRecordedAtUtc = DateTime.UtcNow,
            sDetails = $"Created ticket '{objTicket.sTitle}' ({objTicket.eSeverity})."
        };

        _objDbContext.lstSupportTickets.Add(objTicket);
        _objDbContext.lstAuditLogs.Add(objAudit);
        await _objDbContext.SaveChangesAsync();

        return objTicket;
    }

    public async Task<bool> UpdateTicketAsync(UpdateTicketInput objInput, int iPerformedByUserID)
    {
        SupportTicket? objTicket = await _objDbContext.lstSupportTickets
            .FirstOrDefaultAsync(x => x.iID == objInput.iID);

        if (objTicket is null)
        {
            return false;
        }

        objTicket.sTitle = objInput.sTitle.Trim();
        objTicket.sDescription = objInput.sDescription.Trim();
        objTicket.eSeverity = objInput.eSeverity;
        objTicket.eStatus = objInput.eStatus;
        objTicket.iAssignedToUserID = objInput.iAssignedToUserID;
        objTicket.sResolutionSummary = objInput.sResolutionSummary?.Trim();

        if (objInput.eStatus == TicketStatus.Resolved && objTicket.dtResolvedAtUtc is null)
        {
            objTicket.dtResolvedAtUtc = DateTime.UtcNow;
        }

        AuditLog objAudit = new AuditLog
        {
            iServerNodeID = objTicket.iServerNodeID,
            eEventType = AuditEventType.TicketUpdated,
            iPerformedByUserID = iPerformedByUserID,
            dtRecordedAtUtc = DateTime.UtcNow,
            sDetails = $"Updated ticket #{objTicket.iID} to status {objTicket.eStatus}."
        };

        _objDbContext.lstAuditLogs.Add(objAudit);
        await _objDbContext.SaveChangesAsync();

        return true;
    }
}