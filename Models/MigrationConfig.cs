namespace DentalMigrationTool.Models;

public class MigrationConfig
{
    public string ServerInstance { get; set; } = string.Empty;
    public string SourceDatabase { get; set; } = string.Empty;
    public string TargetDatabase { get; set; } = string.Empty;
    public string TenantId { get; set; } = string.Empty;
    public string TenantName { get; set; } = string.Empty;
    public string TenancyName { get; set; } = string.Empty;
    public string CompanyId { get; set; } = string.Empty;
    public string BranchId { get; set; } = string.Empty;
    public string DefaultDoctorId { get; set; } = string.Empty;
    public string DefaultDoctorName { get; set; } = string.Empty;
    public Dictionary<string, string> DoctorMap { get; set; } = new();
    public string CreatedBy { get; set; } = "migration";
}
