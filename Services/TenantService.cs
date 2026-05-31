using Microsoft.Data.SqlClient;
using DentalMigrationTool.Models;

namespace DentalMigrationTool.Services;

public static class TenantService
{
    public static async Task<TenantInfo?> FindTenantAsync(DbService db, string tenancyName)
    {
        const string sql = """
            SELECT TOP 1
                LOWER(CAST(Id AS NVARCHAR(128))) AS Id,
                TenancyName,
                Name,
                BusinessType
            FROM dbo.Tenant
            WHERE IsDeleted = 0
              AND LOWER(TenancyName) = LOWER(@TenancyName)
            """;

        using var conn = db.OpenTargetAsync();
        var rows = await db.QueryAsync(conn, sql, new SqlParameter("@TenancyName", tenancyName));

        if (rows.Count == 0) return null;

        var r = rows[0];
        return new TenantInfo
        {
            Id = r["Id"]?.ToString() ?? string.Empty,
            TenancyName = r["TenancyName"]?.ToString() ?? string.Empty,
            Name = r["Name"]?.ToString() ?? string.Empty,
            BusinessType = r["BusinessType"] == null ? null : Convert.ToInt32(r["BusinessType"])
        };
    }

    public static async Task<List<CompanyInfo>> GetCompaniesAsync(DbService db, string tenantId)
    {
        const string sql = """
            SELECT
                LOWER(CAST(Id AS NVARCHAR(128))) AS Id,
                Name
            FROM dbo.Company
            WHERE IsDeleted = 0
              AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
            ORDER BY Name
            """;

        using var conn = db.OpenTargetAsync();
        var rows = await db.QueryAsync(conn, sql, new SqlParameter("@TenantId", tenantId));

        return rows.Select(r => new CompanyInfo
        {
            Id = r["Id"]?.ToString() ?? string.Empty,
            Name = r["Name"]?.ToString() ?? string.Empty
        }).ToList();
    }

    public static async Task<List<BranchInfo>> GetBranchesAsync(DbService db, string companyId)
    {
        const string sql = """
            SELECT
                LOWER(CAST(Id AS NVARCHAR(128))) AS Id,
                Name
            FROM dbo.Branch
            WHERE IsDeleted = 0
              AND LOWER(CAST(CompanyId AS NVARCHAR(128))) = LOWER(@CompanyId)
            ORDER BY Name
            """;

        using var conn = db.OpenTargetAsync();
        var rows = await db.QueryAsync(conn, sql, new SqlParameter("@CompanyId", companyId));

        return rows.Select(r => new BranchInfo
        {
            Id = r["Id"]?.ToString() ?? string.Empty,
            Name = r["Name"]?.ToString() ?? string.Empty
        }).ToList();
    }

    public static async Task<List<EmployeeInfo>> SearchEmployeesAsync(DbService db, string tenantId, string search)
    {
        const string sql = """
            SELECT TOP 20
                LOWER(CAST(Id AS NVARCHAR(128))) AS Id,
                RTRIM(Name + ' ' + ISNULL(Surname, '')) AS DisplayName
            FROM dbo.Employee
            WHERE IsDeleted = 0
              AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
              AND (
                    LOWER(Name) LIKE LOWER(@Search)
                 OR LOWER(ISNULL(Surname, '')) LIKE LOWER(@Search)
                 OR LOWER(RTRIM(Name + ' ' + ISNULL(Surname, ''))) LIKE LOWER(@Search)
              )
            ORDER BY Name
            """;

        using var conn = db.OpenTargetAsync();
        var rows = await db.QueryAsync(conn, sql,
            new SqlParameter("@TenantId", tenantId),
            new SqlParameter("@Search", $"%{search}%"));

        return rows.Select(r => new EmployeeInfo
        {
            Id = r["Id"]?.ToString() ?? string.Empty,
            DisplayName = r["DisplayName"]?.ToString() ?? string.Empty
        }).ToList();
    }

    public static async Task<List<EmployeeInfo>> GetAllEmployeesAsync(DbService db, string tenantId)
    {
        const string sql = """
            SELECT
                LOWER(CAST(Id AS NVARCHAR(128))) AS Id,
                RTRIM(Name + ' ' + ISNULL(Surname, '')) AS DisplayName
            FROM dbo.Employee
            WHERE IsDeleted = 0
              AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)
            ORDER BY Name
            """;

        using var conn = db.OpenTargetAsync();
        var rows = await db.QueryAsync(conn, sql, new SqlParameter("@TenantId", tenantId));

        return rows.Select(r => new EmployeeInfo
        {
            Id = r["Id"]?.ToString() ?? string.Empty,
            DisplayName = r["DisplayName"]?.ToString() ?? string.Empty
        }).ToList();
    }

    public static async Task<List<DoctorInfo>> GetSourceDoctorsAsync(DbService db)
    {
        const string sql = """
            SELECT
                LOWER(CAST(Id AS NVARCHAR(128))) AS Id,
                Name
            FROM dbo.Doctor
            ORDER BY Name
            """;

        using var conn = db.OpenSourceAsync();
        var rows = await db.QueryAsync(conn, sql);

        return rows.Select(r => new DoctorInfo
        {
            Id = r["Id"]?.ToString() ?? string.Empty,
            Name = r["Name"]?.ToString() ?? string.Empty
        }).ToList();
    }

    public static async Task<List<SourceCounts>> GetSourceCountsAsync(DbService db)
    {
        var tables = new[]
        {
            ("Medical Conditions",   "SELECT COUNT(*) FROM dbo.MedicalInfo"),
            ("Dental Services",      "SELECT COUNT(*) FROM dbo.MedicalService"),
            ("Patients",             "SELECT COUNT(*) FROM dbo.Patient"),
            ("Prescriptions",        "SELECT COUNT(*) FROM dbo.Prescription"),
            ("Prescription Items",   "SELECT COUNT(*) FROM dbo.PatientMedicalService"),
            ("Appointments",         "SELECT COUNT(*) FROM dbo.Appointment"),
            ("Payments",             "SELECT COUNT(*) FROM dbo.Payment"),
            ("Doctors",              "SELECT COUNT(*) FROM dbo.Doctor"),
            ("Patient Conditions",   "SELECT COUNT(*) FROM dbo.PatientMedicalInfo"),
        };

        var result = new List<SourceCounts>();
        using var conn = db.OpenSourceAsync();

        foreach (var (label, sql) in tables)
        {
            var count = await db.ScalarAsync<int>(conn, sql);
            result.Add(new SourceCounts { TableName = label, Count = count });
        }

        return result;
    }

    public static async Task<List<SourceCounts>> GetDestinationCountsAsync(DbService db, string tenantId)
    {
        var tables = new[]
        {
            ("Medical Conditions",   "SELECT COUNT(*) FROM dbo.MedicalCondition WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Dental Services",      "SELECT COUNT(*) FROM dbo.DentalService WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Patients",             "SELECT COUNT(*) FROM dbo.DentalPatient WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Prescriptions",        "SELECT COUNT(*) FROM dbo.DentalPrescription WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Prescription Items",   "SELECT COUNT(*) FROM dbo.DentalPrescriptionService WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Appointments",         "SELECT COUNT(*) FROM dbo.DentalAppointment WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Payments",             "SELECT COUNT(*) FROM dbo.DentalPrescriptionPayment WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
            ("Patient Conditions",   "SELECT COUNT(*) FROM dbo.DentalPatientMedicalCondition WHERE IsDeleted = 0 AND LOWER(CAST(TenantId AS NVARCHAR(128))) = LOWER(@TenantId)"),
        };

        var result = new List<SourceCounts>();
        using var conn = db.OpenTargetAsync();

        foreach (var (label, sql) in tables)
        {
            var count = await db.ScalarAsync<int>(conn, sql, new SqlParameter("@TenantId", tenantId));
            result.Add(new SourceCounts { TableName = label, Count = count });
        }

        return result;
    }
}
