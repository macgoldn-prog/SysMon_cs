using Microsoft.EntityFrameworkCore;
using sysmon.Data;
using sysmon.Domain;

namespace sysmon.Application;

public class MonitoringService
{
    private readonly AppDbContext _objDbContext;

    public MonitoringService(AppDbContext objDbContext)
    {
        _objDbContext = objDbContext;
    }

    public async Task<List<ServerNode>> GetNodesWithLatestMetricsAsync(int iRecentCount = 20)
    {
        return await _objDbContext.lstServerNodes
            .AsNoTracking()
            .Include(x => x.lstMetrics
                .OrderByDescending(m => m.dtRecordedAtUtc)
                .Take(iRecentCount))
            .OrderBy(x => x.sHostname)
            .ToListAsync();
    }

    public async Task<List<ResourceMetric>> GetNodeMetricsAsync(int iServerNodeID, int iLimit = 50)
    {
        return await _objDbContext.lstResourceMetrics
            .AsNoTracking()
            .Where(x => x.iServerNodeID == iServerNodeID)
            .OrderByDescending(x => x.dtRecordedAtUtc)
            .Take(iLimit)
            .ToListAsync();
    }

    public async Task<ResourceMetric> RecordMetricAsync(
        int iServerNodeID,
        double dCpuUsagePercent,
        double dMemoryUsagePercent,
        double dDiskUsagePercent,
        int iPerformedByUserID)
    {
        ServerNode? objNode = await _objDbContext.lstServerNodes
            .FirstOrDefaultAsync(x => x.iID == iServerNodeID);

        if (objNode is null)
        {
            throw new InvalidOperationException("Server node not found.");
        }

        ResourceMetric objMetric = new ResourceMetric
        {
            iServerNodeID = iServerNodeID,
            dCpuUsagePercent = dCpuUsagePercent,
            dMemoryUsagePercent = dMemoryUsagePercent,
            dDiskUsagePercent = dDiskUsagePercent,
            dtRecordedAtUtc = DateTime.UtcNow
        };

        NodeStatus ePreviousStatus = objNode.eStatus;
        NodeStatus eEvaluatedStatus = EvaluateNodeStatus(objNode, objMetric);
        objNode.eStatus = eEvaluatedStatus;

        _objDbContext.lstResourceMetrics.Add(objMetric);

        if (eEvaluatedStatus != ePreviousStatus)
        {
            AuditLog objAudit = new AuditLog
            {
                iServerNodeID = objNode.iID,
                eEventType = AuditEventType.NodeStatusChanged,
                iPerformedByUserID = iPerformedByUserID,
                dtRecordedAtUtc = DateTime.UtcNow,
                sDetails = $"{objNode.sHostname} changed from {ePreviousStatus} to {eEvaluatedStatus} (CPU {dCpuUsagePercent:F1}%, RAM {dMemoryUsagePercent:F1}%)."
            };

            _objDbContext.lstAuditLogs.Add(objAudit);
        }

        await _objDbContext.SaveChangesAsync();
        return objMetric;
    }

    public NodeStatus EvaluateNodeStatus(ServerNode objNode, ResourceMetric objMetric)
    {
        bool bCpuBreached = objMetric.dCpuUsagePercent >= objNode.dCpuThresholdPercent;
        bool bMemoryBreached = objMetric.dMemoryUsagePercent >= objNode.dMemoryThresholdPercent;

        if (bCpuBreached && bMemoryBreached)
        {
            return NodeStatus.Critical;
        }

        if (bCpuBreached || bMemoryBreached || objMetric.dDiskUsagePercent >= 95.0)
        {
            return NodeStatus.Warning;
        }

        return NodeStatus.Healthy;
    }
}