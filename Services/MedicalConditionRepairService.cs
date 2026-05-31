using Microsoft.Data.SqlClient;
using DentalMigrationTool.Models;

namespace DentalMigrationTool.Services;

public class MedicalConditionRepairService
{
    public async Task<MedicalConditionRepairPreview> PreviewAsync(DbService db, string tenantId, int top = 200)
    {
        using var conn = db.OpenTargetAsync();

        var summarySql = """
            WITH Ranked AS (
                SELECT
                    mc.Id,
                    mc.TenantId,
                    mc.Name,
                    LOWER(LTRIM(RTRIM(mc.Name))) AS NormalizedName,
                    mc.Created,
                    ROW_NUMBER() OVER (
                        PARTITION BY mc.TenantId, LOWER(LTRIM(RTRIM(mc.Name)))
                        ORDER BY ISNULL(mc.Created, '9999-12-31T23:59:59.997') ASC, mc.Id ASC
                    ) AS Rn
                FROM dbo.MedicalCondition mc
                WHERE mc.IsDeleted = 0
                  AND LOWER(CAST(mc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
            ),
            Keepers AS (
                SELECT
                    TenantId,
                    NormalizedName,
                    Id AS KeeperId,
                    Name AS KeeperName
                FROM Ranked
                WHERE Rn = 1
            ),
            Dupes AS (
                SELECT
                    r.Id AS DuplicateId,
                    r.Name AS DuplicateName,
                    r.NormalizedName,
                    k.KeeperId,
                    k.KeeperName
                FROM Ranked r
                INNER JOIN Keepers k
                    ON k.TenantId = r.TenantId
                   AND k.NormalizedName = r.NormalizedName
                WHERE r.Rn > 1
            ),
            Map AS (
                SELECT
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName,
                    AffectedLinks = COUNT(dpmc.Id)
                FROM Dupes d
                LEFT JOIN dbo.DentalPatientMedicalCondition dpmc
                    ON dpmc.MedicalConditionId = d.DuplicateId
                   AND dpmc.IsDeleted = 0
                   AND LOWER(CAST(dpmc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                GROUP BY
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName
            )
            SELECT
                DuplicateConditionRows = COUNT(*),
                DuplicateNameGroups = COUNT(DISTINCT NormalizedName),
                PatientConditionLinksToRepoint = ISNULL(SUM(AffectedLinks), 0)
            FROM Map;
            """;

        var summaryRows = await db.QueryAsync(conn, summarySql, new SqlParameter("@TenantId", tenantId));
        var summary = summaryRows.FirstOrDefault();

        var preview = new MedicalConditionRepairPreview
        {
            TenantId = tenantId,
            DuplicateConditionRows = summary == null || summary["DuplicateConditionRows"] == DBNull.Value ? 0 : Convert.ToInt32(summary["DuplicateConditionRows"]),
            DuplicateNameGroups = summary == null || summary["DuplicateNameGroups"] == DBNull.Value ? 0 : Convert.ToInt32(summary["DuplicateNameGroups"]),
            PatientConditionLinksToRepoint = summary == null || summary["PatientConditionLinksToRepoint"] == DBNull.Value ? 0 : Convert.ToInt32(summary["PatientConditionLinksToRepoint"])
        };

        var topSql = """
            WITH Ranked AS (
                SELECT
                    mc.Id,
                    mc.TenantId,
                    mc.Name,
                    LOWER(LTRIM(RTRIM(mc.Name))) AS NormalizedName,
                    mc.Created,
                    ROW_NUMBER() OVER (
                        PARTITION BY mc.TenantId, LOWER(LTRIM(RTRIM(mc.Name)))
                        ORDER BY ISNULL(mc.Created, '9999-12-31T23:59:59.997') ASC, mc.Id ASC
                    ) AS Rn
                FROM dbo.MedicalCondition mc
                WHERE mc.IsDeleted = 0
                  AND LOWER(CAST(mc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
            ),
            Keepers AS (
                SELECT
                    TenantId,
                    NormalizedName,
                    Id AS KeeperId,
                    Name AS KeeperName
                FROM Ranked
                WHERE Rn = 1
            ),
            Dupes AS (
                SELECT
                    r.Id AS DuplicateId,
                    r.Name AS DuplicateName,
                    r.NormalizedName,
                    k.KeeperId,
                    k.KeeperName
                FROM Ranked r
                INNER JOIN Keepers k
                    ON k.TenantId = r.TenantId
                   AND k.NormalizedName = r.NormalizedName
                WHERE r.Rn > 1
            ),
            Map AS (
                SELECT
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName,
                    AffectedLinks = COUNT(dpmc.Id)
                FROM Dupes d
                LEFT JOIN dbo.DentalPatientMedicalCondition dpmc
                    ON dpmc.MedicalConditionId = d.DuplicateId
                   AND dpmc.IsDeleted = 0
                   AND LOWER(CAST(dpmc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                GROUP BY
                    d.DuplicateId,
                    d.DuplicateName,
                    d.KeeperId,
                    d.KeeperName,
                    d.NormalizedName
            )
            SELECT TOP (@Top)
                NormalizedName,
                KeeperId,
                KeeperName,
                DuplicateId,
                DuplicateName,
                AffectedLinks
            FROM Map
            ORDER BY NormalizedName, DuplicateId;
            """;

        var topRows = await db.QueryAsync(
            conn,
            topSql,
            new SqlParameter("@TenantId", tenantId),
            new SqlParameter("@Top", top));

        preview.TopRows = topRows.Select(r => new MedicalConditionDuplicateRow
        {
            NormalizedName = r["NormalizedName"]?.ToString() ?? string.Empty,
            KeeperId = r["KeeperId"]?.ToString() ?? string.Empty,
            KeeperName = r["KeeperName"]?.ToString() ?? string.Empty,
            DuplicateId = r["DuplicateId"]?.ToString() ?? string.Empty,
            DuplicateName = r["DuplicateName"]?.ToString() ?? string.Empty,
            AffectedLinks = r["AffectedLinks"] == null ? 0 : Convert.ToInt32(r["AffectedLinks"])
        }).ToList();

        return preview;
    }

    public async Task<MedicalConditionRepairResult> ApplyAsync(DbService db, string tenantId)
    {
        using var conn = db.OpenTargetAsync();
        await using var tx = await conn.BeginTransactionAsync();

        try
        {
            const string sql = """
                SET NOCOUNT ON;

                IF OBJECT_ID('tempdb..#Map') IS NOT NULL DROP TABLE #Map;

                WITH Ranked AS (
                    SELECT
                        mc.Id,
                        mc.TenantId,
                        mc.Name,
                        LOWER(LTRIM(RTRIM(mc.Name))) AS NormalizedName,
                        mc.Created,
                        ROW_NUMBER() OVER (
                            PARTITION BY mc.TenantId, LOWER(LTRIM(RTRIM(mc.Name)))
                            ORDER BY ISNULL(mc.Created, '9999-12-31T23:59:59.997') ASC, mc.Id ASC
                        ) AS Rn
                    FROM dbo.MedicalCondition mc
                    WHERE mc.IsDeleted = 0
                      AND LOWER(CAST(mc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
                ),
                Keepers AS (
                    SELECT
                        TenantId,
                        NormalizedName,
                        Id AS KeeperId
                    FROM Ranked
                    WHERE Rn = 1
                ),
                Dupes AS (
                    SELECT
                        r.Id AS DuplicateId,
                        k.KeeperId,
                        r.NormalizedName
                    FROM Ranked r
                    INNER JOIN Keepers k
                        ON k.TenantId = r.TenantId
                       AND k.NormalizedName = r.NormalizedName
                    WHERE r.Rn > 1
                )
                SELECT
                    d.DuplicateId,
                    d.KeeperId,
                    d.NormalizedName
                INTO #Map
                FROM Dupes d;

                UPDATE dpmc
                SET dpmc.MedicalConditionId = m.KeeperId
                FROM dbo.DentalPatientMedicalCondition dpmc
                INNER JOIN #Map m
                    ON m.DuplicateId = dpmc.MedicalConditionId
                WHERE dpmc.IsDeleted = 0
                  AND LOWER(CAST(dpmc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId);

                DECLARE @Repointed INT = @@ROWCOUNT;

                UPDATE mc
                SET
                    mc.IsDeleted = 1,
                    mc.Modified = SYSUTCDATETIME(),
                    mc.ModifiedBy = NULL
                FROM dbo.MedicalCondition mc
                INNER JOIN #Map m
                    ON m.DuplicateId = mc.Id
                WHERE mc.IsDeleted = 0
                  AND LOWER(CAST(mc.TenantId AS NVARCHAR(128))) = LOWER(@TenantId);

                DECLARE @SoftDeleted INT = @@ROWCOUNT;
                DECLARE @Dupes INT = (SELECT COUNT(*) FROM #Map);

                SELECT
                    RepointedPatientConditionLinks = @Repointed,
                    SoftDeletedDuplicateConditions = @SoftDeleted,
                    DuplicateRowsDetected = @Dupes;
                """;

            await using var cmd = new SqlCommand(sql, conn, (SqlTransaction)tx)
            {
                CommandTimeout = 300
            };
            cmd.Parameters.AddRange(new[] { new SqlParameter("@TenantId", tenantId) });

            var result = new MedicalConditionRepairResult
            {
                TenantId = tenantId
            };

            await using (var reader = await cmd.ExecuteReaderAsync())
            {
                if (await reader.ReadAsync())
                {
                    result.RepointedPatientConditionLinks = reader["RepointedPatientConditionLinks"] == DBNull.Value ? 0 : Convert.ToInt32(reader["RepointedPatientConditionLinks"]);
                    result.SoftDeletedDuplicateConditions = reader["SoftDeletedDuplicateConditions"] == DBNull.Value ? 0 : Convert.ToInt32(reader["SoftDeletedDuplicateConditions"]);
                    result.DuplicateRowsDetected = reader["DuplicateRowsDetected"] == DBNull.Value ? 0 : Convert.ToInt32(reader["DuplicateRowsDetected"]);
                }
            }

            await tx.CommitAsync();
            return result;
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }
    }
}
