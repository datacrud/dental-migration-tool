using Spectre.Console;
using DentalMigrationTool.Models;
using DentalMigrationTool.Services;

// ────────────────────────────────────────────────────────────────────────────
// Header
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Clear();
AnsiConsole.Write(new FigletText("Dental Migration").Color(Color.Aqua));
AnsiConsole.MarkupLine("[bold aqua]RecoCRM — DentalChamber Data Migration Tool v1.0[/]");
AnsiConsole.MarkupLine("[grey]Migrates DentalChamber data into a RecoCRM tenant using Windows Auth / Integrated Security[/]");
AnsiConsole.WriteLine();

// ────────────────────────────────────────────────────────────────────────────
// Step 1: Connection Setup
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 1: Connection Setup[/]"));
AnsiConsole.WriteLine();

string server = AnsiConsole.Ask(
    "[green]SQL Server instance[/] [[.\\SQLEXPRESS]]:",
    @".\SQLEXPRESS");

string sourceDb = AnsiConsole.Ask(
    "[green]Source database (DentalChamber)[/] [[DentalChamber]]:",
    "DentalChamber");

string targetDb = AnsiConsole.Ask(
    "[green]Target database (RecoCRM)[/] [[RecoCrmDb]]:",
    "RecoCrmDb");

AnsiConsole.WriteLine();

var db = new DbService(server, sourceDb, targetDb);

bool connectionsOk = false;
await AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .StartAsync("Testing connections...", async _ =>
    {
        connectionsOk = await db.TestConnectionsAsync();
    });

if (!connectionsOk)
{
    AnsiConsole.MarkupLine("[bold red]One or more connections failed. Please check your server name and database names, then retry.[/]");
    AnsiConsole.MarkupLine("[grey]Press any key to exit...[/]");
    Console.ReadKey(true);
    return 1;
}

AnsiConsole.MarkupLine("[bold green]Both connections successful.[/]");
AnsiConsole.WriteLine();

// ────────────────────────────────────────────────────────────────────────────
// Step 2: Tenant Selection
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 2: Tenant Selection[/]"));
AnsiConsole.WriteLine();

TenantInfo? tenant = null;

while (tenant == null)
{
    string tenancyInput = AnsiConsole.Ask<string>("[green]Enter tenancy name[/] (e.g. [grey]dentalclinic[/]):");

    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Looking up tenant...", async _ =>
        {
            tenant = await TenantService.FindTenantAsync(db, tenancyInput);
        });

    if (tenant == null)
    {
        AnsiConsole.MarkupLine($"[red]No tenant found with tenancy name '[bold]{tenancyInput}[/]'.[/]");
        if (!AnsiConsole.Confirm("Try a different tenancy name?"))
        {
            AnsiConsole.MarkupLine("[grey]Exiting.[/]");
            return 1;
        }
    }
}

// Display tenant details
var tenantTable = new Table()
    .Border(TableBorder.Rounded)
    .AddColumn("[grey]Field[/]")
    .AddColumn("[white]Value[/]");

string businessTypeLabel = tenant.BusinessType switch
{
    1 => "General",
    2 => "Pharmacy",
    3 => "Dental Clinic",
    4 => "Diagnostic",
    _ => tenant.BusinessType.HasValue ? tenant.BusinessType.Value.ToString() : "[grey]Not set[/]"
};

tenantTable.AddRow("Id", tenant.Id);
tenantTable.AddRow("Tenancy Name", tenant.TenancyName);
tenantTable.AddRow("Display Name", tenant.Name);
tenantTable.AddRow("Business Type", businessTypeLabel);

AnsiConsole.Write(tenantTable);
AnsiConsole.WriteLine();

if (tenant.BusinessType != 3)
{
    AnsiConsole.MarkupLine($"[yellow]Warning: BusinessType is '{businessTypeLabel}', not 'Dental Clinic' (3). " +
        "Make sure you have selected the correct tenant.[/]");
    AnsiConsole.WriteLine();
}

if (!AnsiConsole.Confirm($"Proceed with tenant [bold]{tenant.Name}[/] ({tenant.TenancyName})?"))
{
    AnsiConsole.MarkupLine("[grey]Exiting.[/]");
    return 1;
}

AnsiConsole.WriteLine();

bool ReturnToOperationMenu()
{
    AnsiConsole.WriteLine();
    string next = AnsiConsole.Prompt(
        new SelectionPrompt<string>()
            .Title("[green]What do you want to do next?[/]")
            .AddChoices(
                "Back to operation menu",
                "Exit app"));

    return next == "Back to operation menu";
}

// ────────────────────────────────────────────────────────────────────────────
// Step 3: Operation Mode
// ────────────────────────────────────────────────────────────────────────────
OperationMenu:
AnsiConsole.Write(new Rule("[bold yellow]Step 3: Operation Mode[/]"));
AnsiConsole.WriteLine();

string operation = AnsiConsole.Prompt(
    new SelectionPrompt<string>()
        .Title("[green]Choose operation:[/]")
        .AddChoices(
            "Run data migration",
            "Compare source vs destination counts (tenant)",
            "Preview duplicate medical conditions (tenant)",
            "Fix duplicate medical conditions (tenant)",
            "Preview duplicate dental services (tenant)",
            "Fix duplicate dental services (tenant)",
            "Exit app"));

AnsiConsole.WriteLine();

if (operation == "Exit app")
{
    AnsiConsole.MarkupLine("[grey]Exiting.[/]");
    return 0;
}

if (operation == "Compare source vs destination counts (tenant)")
{
    List<SourceCounts> comparisonSourceCounts = new();
    List<SourceCounts> comparisonDestinationCounts = new();

    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Collecting source and destination counts...", async _ =>
        {
            comparisonSourceCounts = await TenantService.GetSourceCountsAsync(db);
            comparisonDestinationCounts = await TenantService.GetDestinationCountsAsync(db, tenant.Id);
        });

    var comparableLabels = new[]
    {
        "Medical Conditions",
        "Dental Services",
        "Patients",
        "Prescriptions",
        "Prescription Items",
        "Appointments",
        "Payments",
        "Patient Conditions"
    };

    var compareTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Entity[/]")
        .AddColumn(new TableColumn("[grey]Source[/]").RightAligned())
        .AddColumn(new TableColumn("[grey]Destination[/]").RightAligned())
        .AddColumn(new TableColumn("[grey]Delta[/]").RightAligned())
        .AddColumn("[grey]Status[/]");

    foreach (var label in comparableLabels)
    {
        int src = comparisonSourceCounts.FirstOrDefault(x => x.TableName == label)?.Count ?? 0;
        int dst = comparisonDestinationCounts.FirstOrDefault(x => x.TableName == label)?.Count ?? 0;
        int delta = dst - src;
        string deltaText = delta == 0 ? "0" : (delta > 0 ? $"+{delta:N0}" : $"{delta:N0}");
        string status = delta == 0 ? "[green]Match[/]" : "[yellow]Diff[/]";

        compareTable.AddRow(
            label,
            src.ToString("N0"),
            dst.ToString("N0"),
            delta == 0 ? $"[green]{deltaText}[/]" : $"[yellow]{deltaText}[/]",
            status);
    }

    int mismatches = comparableLabels.Count(label =>
        (comparisonSourceCounts.FirstOrDefault(x => x.TableName == label)?.Count ?? 0)
        != (comparisonDestinationCounts.FirstOrDefault(x => x.TableName == label)?.Count ?? 0));

    AnsiConsole.Write(new Rule("[bold yellow]Source vs Destination Comparison[/]"));
    AnsiConsole.Write(compareTable);
    AnsiConsole.WriteLine();

    if (mismatches == 0)
    {
        AnsiConsole.MarkupLine("[bold green]All compared entities match between source and destination counts.[/]");
    }
    else
    {
        AnsiConsole.MarkupLine($"[yellow]{mismatches} entity group(s) have count differences. Review mapping or pre-existing tenant data.[/]");
    }

    if (ReturnToOperationMenu())
        goto OperationMenu;
    return 0;
}

if (operation is "Preview duplicate dental services (tenant)" or "Fix duplicate dental services (tenant)")
{
    var repairService = new DentalServiceRepairService();
    DentalServiceRepairPreview preview = new();

    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Analyzing tenant dental-service duplicates...", async _ =>
        {
            preview = await repairService.PreviewAsync(db, tenant.Id, 200);
        });

    var repairSummary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Metric[/]")
        .AddColumn(new TableColumn("[grey]Value[/]").RightAligned());

    repairSummary.AddRow("Tenant Id", Markup.Escape(preview.TenantId));
    repairSummary.AddRow("Duplicate service rows", preview.DuplicateServiceRows.ToString("N0"));
    repairSummary.AddRow("Duplicate name groups", preview.DuplicateNameGroups.ToString("N0"));
    repairSummary.AddRow("Prescription-service links to repoint", preview.PrescriptionLinksToRepoint.ToString("N0"));
    repairSummary.AddRow("Treatment-service links to repoint", preview.TreatmentLinksToRepoint.ToString("N0"));

    AnsiConsole.Write(new Rule("[bold yellow]Dental Service Duplicate Preview[/]"));
    AnsiConsole.Write(repairSummary);
    AnsiConsole.WriteLine();

    if (preview.TopRows.Count > 0)
    {
        var detailsTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Normalized Name[/]")
            .AddColumn("[grey]Keeper Name[/]")
            .AddColumn("[grey]Duplicate Name[/]")
            .AddColumn(new TableColumn("[grey]Rx Links[/]").RightAligned())
            .AddColumn(new TableColumn("[grey]Tx Links[/]").RightAligned())
            .AddColumn("[grey]Keeper Id[/]")
            .AddColumn("[grey]Duplicate Id[/]");

        foreach (var row in preview.TopRows)
        {
            detailsTable.AddRow(
                Markup.Escape(row.NormalizedName),
                Markup.Escape(row.KeeperName),
                Markup.Escape(row.DuplicateName),
                row.AffectedPrescriptionLinks.ToString("N0"),
                row.AffectedTreatmentLinks.ToString("N0"),
                Markup.Escape(row.KeeperId),
                Markup.Escape(row.DuplicateId));
        }

        AnsiConsole.MarkupLine("[grey]Showing top duplicate rows (up to 200):[/]");
        AnsiConsole.Write(detailsTable);
        AnsiConsole.WriteLine();
    }
    else
    {
        AnsiConsole.MarkupLine("[green]No duplicate dental services detected for this tenant.[/]");
    }

    if (operation == "Preview duplicate dental services (tenant)")
    {
        AnsiConsole.MarkupLine("[bold green]Preview completed. No data changed.[/]");
        if (ReturnToOperationMenu())
            goto OperationMenu;
        return 0;
    }

    if (preview.DuplicateServiceRows == 0)
    {
        AnsiConsole.MarkupLine("[green]Nothing to fix.[/]");
        if (ReturnToOperationMenu())
            goto OperationMenu;
        return 0;
    }

    AnsiConsole.MarkupLine("[yellow]Fix mode will repoint dependent links and soft-delete duplicate dental-service rows for this tenant.[/]");
    if (!AnsiConsole.Confirm("Proceed with fix now?"))
    {
        AnsiConsole.MarkupLine("[grey]Cancelled by user. No data changed.[/]");
        if (ReturnToOperationMenu())
            goto OperationMenu;
        return 0;
    }

    DentalServiceRepairResult repairResult = new();
    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Applying tenant repair...", async _ =>
        {
            repairResult = await repairService.ApplyAsync(db, tenant.Id);
        });

    var resultTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Action[/]")
        .AddColumn(new TableColumn("[grey]Count[/]").RightAligned());

    resultTable.AddRow("Duplicate rows detected", repairResult.DuplicateRowsDetected.ToString("N0"));
    resultTable.AddRow("Prescription-service links repointed", repairResult.RepointedPrescriptionServiceLinks.ToString("N0"));
    resultTable.AddRow("Treatment-service links repointed", repairResult.RepointedTreatmentServiceLinks.ToString("N0"));
    resultTable.AddRow("Duplicate dental services soft-deleted", repairResult.SoftDeletedDuplicateServices.ToString("N0"));

    AnsiConsole.Write(new Rule("[bold yellow]Fix Result[/]"));
    AnsiConsole.Write(resultTable);
    AnsiConsole.WriteLine();

    DentalServiceRepairPreview postPreview = new();
    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Running post-fix validation...", async _ =>
        {
            postPreview = await repairService.PreviewAsync(db, tenant.Id, 50);
        });

    AnsiConsole.MarkupLine($"[grey]Post-fix duplicate rows:[/] [bold]{postPreview.DuplicateServiceRows:N0}[/]");
    AnsiConsole.MarkupLine($"[grey]Post-fix duplicate groups:[/] [bold]{postPreview.DuplicateNameGroups:N0}[/]");

    using (var fixConn = db.OpenTargetAsync())
    {
        int activeDentalServices = await db.ScalarAsync<int>(fixConn,
            "SELECT COUNT(*) FROM dbo.DentalService WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", tenant.Id));

        int activeRxLinks = await db.ScalarAsync<int>(fixConn,
            "SELECT COUNT(*) FROM dbo.DentalPrescriptionService WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", tenant.Id));

        int activeTxLinks = await db.ScalarAsync<int>(fixConn,
            "SELECT COUNT(*) FROM dbo.DentalTreatmentService WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", tenant.Id));

        var fixCountTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Resultant Table[/]")
            .AddColumn(new TableColumn("[grey]Active Count[/]").RightAligned());

        fixCountTable.AddRow("DentalService", activeDentalServices.ToString("N0"));
        fixCountTable.AddRow("DentalPrescriptionService", activeRxLinks.ToString("N0"));
        fixCountTable.AddRow("DentalTreatmentService", activeTxLinks.ToString("N0"));

        AnsiConsole.Write(new Rule("[bold yellow]Post-Fix Resultant Counts[/]"));
        AnsiConsole.Write(fixCountTable);
        AnsiConsole.WriteLine();
    }

    AnsiConsole.MarkupLine("[bold green]Tenant repair completed.[/]");
    if (ReturnToOperationMenu())
        goto OperationMenu;
    return 0;
}

if (operation is "Preview duplicate medical conditions (tenant)" or "Fix duplicate medical conditions (tenant)")
{
    var repairService = new MedicalConditionRepairService();
    MedicalConditionRepairPreview preview = new();

    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Analyzing tenant medical-condition duplicates...", async _ =>
        {
            preview = await repairService.PreviewAsync(db, tenant.Id, 200);
        });

    var repairSummary = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Metric[/]")
        .AddColumn(new TableColumn("[grey]Value[/]").RightAligned());

    repairSummary.AddRow("Tenant Id", Markup.Escape(preview.TenantId));
    repairSummary.AddRow("Duplicate condition rows", preview.DuplicateConditionRows.ToString("N0"));
    repairSummary.AddRow("Duplicate name groups", preview.DuplicateNameGroups.ToString("N0"));
    repairSummary.AddRow("Patient-condition links to repoint", preview.PatientConditionLinksToRepoint.ToString("N0"));

    AnsiConsole.Write(new Rule("[bold yellow]Medical Condition Duplicate Preview[/]"));
    AnsiConsole.Write(repairSummary);
    AnsiConsole.WriteLine();

    if (preview.TopRows.Count > 0)
    {
        var detailsTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Normalized Name[/]")
            .AddColumn("[grey]Keeper Name[/]")
            .AddColumn("[grey]Duplicate Name[/]")
            .AddColumn("[grey]Keeper Id[/]")
            .AddColumn("[grey]Duplicate Id[/]")
            .AddColumn(new TableColumn("[grey]Affected Links[/]").RightAligned());

        foreach (var row in preview.TopRows)
        {
            detailsTable.AddRow(
                Markup.Escape(row.NormalizedName),
                Markup.Escape(row.KeeperName),
                Markup.Escape(row.DuplicateName),
                Markup.Escape(row.KeeperId),
                Markup.Escape(row.DuplicateId),
                row.AffectedLinks.ToString("N0"));
        }

        AnsiConsole.MarkupLine("[grey]Showing top duplicate rows (up to 200):[/]");
        AnsiConsole.Write(detailsTable);
        AnsiConsole.WriteLine();
    }
    else
    {
        AnsiConsole.MarkupLine("[green]No duplicate medical conditions detected for this tenant.[/]");
    }

    if (operation == "Preview duplicate medical conditions (tenant)")
    {
        AnsiConsole.MarkupLine("[bold green]Preview completed. No data changed.[/]");
        if (ReturnToOperationMenu())
            goto OperationMenu;
        return 0;
    }

    if (preview.DuplicateConditionRows == 0)
    {
        AnsiConsole.MarkupLine("[green]Nothing to fix.[/]");
        if (ReturnToOperationMenu())
            goto OperationMenu;
        return 0;
    }

    AnsiConsole.MarkupLine("[yellow]Fix mode will repoint patient links and soft-delete duplicate medical-condition rows for this tenant.[/]");
    if (!AnsiConsole.Confirm("Proceed with fix now?"))
    {
        AnsiConsole.MarkupLine("[grey]Cancelled by user. No data changed.[/]");
        if (ReturnToOperationMenu())
            goto OperationMenu;
        return 0;
    }

    MedicalConditionRepairResult repairResult = new();
    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Applying tenant repair...", async _ =>
        {
            repairResult = await repairService.ApplyAsync(db, tenant.Id);
        });

    var resultTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Action[/]")
        .AddColumn(new TableColumn("[grey]Count[/]").RightAligned());

    resultTable.AddRow("Duplicate rows detected", repairResult.DuplicateRowsDetected.ToString("N0"));
    resultTable.AddRow("Patient-condition links repointed", repairResult.RepointedPatientConditionLinks.ToString("N0"));
    resultTable.AddRow("Duplicate conditions soft-deleted", repairResult.SoftDeletedDuplicateConditions.ToString("N0"));

    AnsiConsole.Write(new Rule("[bold yellow]Fix Result[/]"));
    AnsiConsole.Write(resultTable);
    AnsiConsole.WriteLine();

    MedicalConditionRepairPreview postPreview = new();
    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Running post-fix validation...", async _ =>
        {
            postPreview = await repairService.PreviewAsync(db, tenant.Id, 50);
        });

    AnsiConsole.MarkupLine($"[grey]Post-fix duplicate rows:[/] [bold]{postPreview.DuplicateConditionRows:N0}[/]");
    AnsiConsole.MarkupLine($"[grey]Post-fix duplicate groups:[/] [bold]{postPreview.DuplicateNameGroups:N0}[/]");

    using (var fixConn = db.OpenTargetAsync())
    {
        int activeMedicalConditions = await db.ScalarAsync<int>(fixConn,
            "SELECT COUNT(*) FROM dbo.MedicalCondition WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", tenant.Id));

        int activePatientConditionLinks = await db.ScalarAsync<int>(fixConn,
            "SELECT COUNT(*) FROM dbo.DentalPatientMedicalCondition WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", tenant.Id));

        var fixCountTable = new Table()
            .Border(TableBorder.Rounded)
            .AddColumn("[grey]Resultant Table[/]")
            .AddColumn(new TableColumn("[grey]Active Count[/]").RightAligned());

        fixCountTable.AddRow("MedicalCondition", activeMedicalConditions.ToString("N0"));
        fixCountTable.AddRow("DentalPatientMedicalCondition", activePatientConditionLinks.ToString("N0"));

        AnsiConsole.Write(new Rule("[bold yellow]Post-Fix Resultant Counts[/]"));
        AnsiConsole.Write(fixCountTable);
        AnsiConsole.WriteLine();
    }

    AnsiConsole.MarkupLine("[bold green]Tenant repair completed.[/]");
    if (ReturnToOperationMenu())
        goto OperationMenu;
    return 0;
}

// ────────────────────────────────────────────────────────────────────────────
// Step 4: Company & Branch
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 4: Company & Branch[/]"));
AnsiConsole.WriteLine();

List<CompanyInfo> companies = new();
await AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .StartAsync("Loading companies...", async _ =>
    {
        companies = await TenantService.GetCompaniesAsync(db, tenant.Id);
    });

if (companies.Count == 0)
{
    AnsiConsole.MarkupLine("[bold red]No companies found for this tenant. Ensure the tenant has at least one company.[/]");
    return 1;
}

CompanyInfo selectedCompany;
if (companies.Count == 1)
{
    selectedCompany = companies[0];
    AnsiConsole.MarkupLine($"[green]Auto-selected company:[/] [bold]{selectedCompany.Name}[/]");
}
else
{
    selectedCompany = AnsiConsole.Prompt(
        new SelectionPrompt<CompanyInfo>()
            .Title("[green]Select company:[/]")
            .UseConverter(c => c.Name)
            .AddChoices(companies));
}

AnsiConsole.WriteLine();

List<BranchInfo> branches = new();
await AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .StartAsync("Loading branches...", async _ =>
    {
        branches = await TenantService.GetBranchesAsync(db, selectedCompany.Id);
    });

if (branches.Count == 0)
{
    AnsiConsole.MarkupLine("[bold red]No branches found for the selected company. Ensure the company has at least one branch.[/]");
    return 1;
}

BranchInfo selectedBranch;
if (branches.Count == 1)
{
    selectedBranch = branches[0];
    AnsiConsole.MarkupLine($"[green]Auto-selected branch:[/] [bold]{selectedBranch.Name}[/]");
}
else
{
    selectedBranch = AnsiConsole.Prompt(
        new SelectionPrompt<BranchInfo>()
            .Title("[green]Select branch:[/]")
            .UseConverter(b => b.Name)
            .AddChoices(branches));
}

AnsiConsole.WriteLine();
AnsiConsole.MarkupLine($"[grey]Company:[/] [bold]{selectedCompany.Name}[/]  [grey]Branch:[/] [bold]{selectedBranch.Name}[/]");
AnsiConsole.WriteLine();

// ────────────────────────────────────────────────────────────────────────────
// Step 4: Doctor Mapping
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 4: Doctor Mapping[/]"));
AnsiConsole.WriteLine();

List<DoctorInfo> sourceDoctors = new();
await AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .StartAsync("Loading source doctors...", async _ =>
    {
        sourceDoctors = await TenantService.GetSourceDoctorsAsync(db);
    });

var doctorMap = new Dictionary<string, string>();

if (sourceDoctors.Count == 0)
{
    AnsiConsole.MarkupLine("[grey]No doctors found in source database. Skipping doctor mapping.[/]");
}
else
{
    AnsiConsole.MarkupLine($"[green]{sourceDoctors.Count} doctor(s) found in source database.[/]");
    AnsiConsole.MarkupLine("[grey]For each doctor, type a search term to find the matching RecoCRM employee, or press Enter to skip.[/]");
    AnsiConsole.WriteLine();

    foreach (var doctor in sourceDoctors)
    {
        AnsiConsole.MarkupLine($"[bold]Doctor:[/] [aqua]{doctor.Name}[/] [grey](id: {doctor.Id})[/]");

        string search = AnsiConsole.Ask<string>(
            "  Search term (or Enter to skip) [[skip]]:", "skip");

        if (string.IsNullOrWhiteSpace(search) || search.Equals("skip", StringComparison.OrdinalIgnoreCase))
        {
            AnsiConsole.MarkupLine("  [grey]Skipped — will use default doctor.[/]");
            AnsiConsole.WriteLine();
            continue;
        }

        List<EmployeeInfo> matches = new();
        await AnsiConsole.Status()
            .Spinner(Spinner.Known.Dots)
            .StartAsync("Searching employees...", async _ =>
            {
                matches = await TenantService.SearchEmployeesAsync(db, tenant.Id, search);
            });

        if (matches.Count == 0)
        {
            AnsiConsole.MarkupLine($"  [yellow]No employees found matching '{search}'. Skipping.[/]");
            AnsiConsole.WriteLine();
            continue;
        }

        // Add a "skip" option at the end
        var skipEntry = new EmployeeInfo { Id = "__skip__", DisplayName = "(Skip — use default doctor)" };
        matches.Add(skipEntry);

        var selected = AnsiConsole.Prompt(
            new SelectionPrompt<EmployeeInfo>()
                .Title("  [green]Select matching employee:[/]")
                .UseConverter(e => e.DisplayName)
                .AddChoices(matches));

        if (selected.Id != "__skip__")
        {
            doctorMap[doctor.Id.ToLower()] = selected.Id.ToLower();
            AnsiConsole.MarkupLine($"  [green]Mapped → {selected.DisplayName}[/]");
        }
        else
        {
            AnsiConsole.MarkupLine("  [grey]Skipped — will use default doctor.[/]");
        }

        AnsiConsole.WriteLine();
    }
}

// Default doctor (required)
AnsiConsole.MarkupLine("[bold]Select default doctor[/] (used for unmapped doctors and appointments):");
AnsiConsole.MarkupLine("[grey]This employee will be assigned to appointments without a mapped doctor.[/]");
AnsiConsole.WriteLine();

EmployeeInfo? defaultDoctor = null;

while (defaultDoctor == null)
{
    string defaultSearch = AnsiConsole.Ask<string>("[green]Search for default doctor[/]:");

    List<EmployeeInfo> defaultMatches = new();
    await AnsiConsole.Status()
        .Spinner(Spinner.Known.Dots)
        .StartAsync("Searching employees...", async _ =>
        {
            defaultMatches = await TenantService.SearchEmployeesAsync(db, tenant.Id, defaultSearch);
        });

    if (defaultMatches.Count == 0)
    {
        AnsiConsole.MarkupLine($"[yellow]No employees found matching '{defaultSearch}'. Try again.[/]");
        continue;
    }

    defaultDoctor = AnsiConsole.Prompt(
        new SelectionPrompt<EmployeeInfo>()
            .Title("[green]Select default doctor:[/]")
            .UseConverter(e => e.DisplayName)
            .AddChoices(defaultMatches));
}

AnsiConsole.MarkupLine($"[green]Default doctor:[/] [bold]{defaultDoctor.DisplayName}[/]");
AnsiConsole.WriteLine();

// Show doctor mapping summary
if (doctorMap.Count > 0)
{
    var mapTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Source Doctor[/]")
        .AddColumn("[grey]Mapped To (RecoCRM Employee)[/]");

    // We need to show names — build a reverse lookup for display
    foreach (var (srcId, tgtId) in doctorMap)
    {
        var srcDoctor = sourceDoctors.FirstOrDefault(d => d.Id == srcId);
        mapTable.AddRow(srcDoctor?.Name ?? srcId, tgtId);
    }

    AnsiConsole.Write(mapTable);
    AnsiConsole.WriteLine();
}

// ────────────────────────────────────────────────────────────────────────────
// Build config
// ────────────────────────────────────────────────────────────────────────────
var config = new MigrationConfig
{
    ServerInstance = server,
    SourceDatabase = sourceDb,
    TargetDatabase = targetDb,
    TenantId = tenant.Id,
    TenantName = tenant.Name,
    TenancyName = tenant.TenancyName,
    CompanyId = selectedCompany.Id,
    BranchId = selectedBranch.Id,
    DefaultDoctorId = defaultDoctor.Id,
    DefaultDoctorName = defaultDoctor.DisplayName,
    DoctorMap = doctorMap
};

// ────────────────────────────────────────────────────────────────────────────
// Step 5: Preview Source Data
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 5: Source Data Preview[/]"));
AnsiConsole.WriteLine();

List<SourceCounts> sourceCounts = new();
await AnsiConsole.Status()
    .Spinner(Spinner.Known.Dots)
    .StartAsync("Counting source records...", async _ =>
    {
        sourceCounts = await TenantService.GetSourceCountsAsync(db);
    });

var previewTable = new Table()
    .Border(TableBorder.Rounded)
    .AddColumn("[grey]Source Table[/]")
    .AddColumn(new TableColumn("[grey]Record Count[/]").RightAligned());

foreach (var sc in sourceCounts)
{
    previewTable.AddRow(sc.TableName, sc.Count.ToString("N0"));
}

AnsiConsole.Write(previewTable);
AnsiConsole.WriteLine();

// Configuration summary
AnsiConsole.MarkupLine("[bold]Migration configuration:[/]");
AnsiConsole.MarkupLine($"  Tenant:   [aqua]{config.TenantName}[/] ({config.TenancyName})");
AnsiConsole.MarkupLine($"  Company:  [aqua]{selectedCompany.Name}[/]");
AnsiConsole.MarkupLine($"  Branch:   [aqua]{selectedBranch.Name}[/]");
AnsiConsole.MarkupLine($"  Default Doctor: [aqua]{config.DefaultDoctorName}[/]");
AnsiConsole.MarkupLine($"  Doctor mappings: [aqua]{doctorMap.Count}[/]");
AnsiConsole.WriteLine();

if (!AnsiConsole.Confirm("[bold]Proceed with migration?[/] (This will INSERT records into RecoCRM)"))
{
    AnsiConsole.MarkupLine("[grey]Migration cancelled.[/]");
    if (ReturnToOperationMenu())
        goto OperationMenu;
    return 0;
}

AnsiConsole.WriteLine();

// ────────────────────────────────────────────────────────────────────────────
// Step 6: Execute Migration
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 6: Executing Migration[/]"));
AnsiConsole.WriteLine();

List<StepResult> stepResults = new();

var stepNames = new[]
{
    "Medical Conditions",
    "Dental Services",
    "Dental Patients",
    "Dental Prescriptions",
    "Prescription Services",
    "Appointments",
    "Prescription Payments",
    "Legacy Treatments",
    "Treatment Services",
    "Patient Medical Conditions"
};

int currentStep = 0;
var logMessages = new List<string>();

try
{
    await AnsiConsole.Progress()
        .AutoRefresh(true)
        .AutoClear(false)
        .HideCompleted(false)
        .Columns(
            new TaskDescriptionColumn(),
            new ProgressBarColumn(),
            new PercentageColumn(),
            new SpinnerColumn())
        .StartAsync(async ctx =>
        {
            var tasks = stepNames.Select(name =>
                ctx.AddTask($"[grey]{name}[/]", maxValue: 1)).ToArray();

            var runner = new MigrationRunner();
            stepResults = await runner.RunAsync(config, db, msg =>
            {
                logMessages.Add(msg);
                // Detect step completion by log prefix
                if (msg.StartsWith("Step ") && currentStep < tasks.Length)
                {
                    if (currentStep > 0)
                    {
                        tasks[currentStep - 1].Value = 1;
                        tasks[currentStep - 1].Description = $"[green]{stepNames[currentStep - 1]}[/]";
                    }
                    currentStep++;
                    tasks[currentStep - 1].Description = $"[aqua]{stepNames[currentStep - 1]}[/]";
                    tasks[currentStep - 1].StartTask();
                }
            });

            // Mark last task complete
            if (currentStep > 0 && currentStep <= tasks.Length)
            {
                tasks[currentStep - 1].Value = 1;
                tasks[currentStep - 1].Description = $"[green]{stepNames[currentStep - 1]}[/]";
            }
            // Mark any remaining tasks done
            for (int i = currentStep; i < tasks.Length; i++)
            {
                tasks[i].Value = 1;
            }
        });
}
catch (Exception ex)
{
    AnsiConsole.MarkupLine($"[bold red]Migration failed during step {currentStep}:[/]");
    AnsiConsole.WriteException(ex);
    AnsiConsole.WriteLine();
    AnsiConsole.MarkupLine("[yellow]The migration is idempotent — you can re-run after fixing the issue.[/]");
    if (ReturnToOperationMenu())
        goto OperationMenu;
    return 1;
}

AnsiConsole.WriteLine();

// Print log messages for transparency
AnsiConsole.MarkupLine("[grey]Migration log:[/]");
foreach (var msg in logMessages)
{
    AnsiConsole.MarkupLine($"  [grey]{Markup.Escape(msg)}[/]");
}

AnsiConsole.WriteLine();

// ────────────────────────────────────────────────────────────────────────────
// Step 7: Verification Summary
// ────────────────────────────────────────────────────────────────────────────
AnsiConsole.Write(new Rule("[bold yellow]Step 7: Verification Summary[/]"));
AnsiConsole.WriteLine();

// Map step results to source counts for side-by-side comparison
var verifyMappings = new[]
{
    ("Medical Conditions",        "Medical Conditions"),
    ("Dental Services",           "Dental Services"),
    ("Dental Patients",           "Patients"),
    ("Dental Prescriptions",      "Prescriptions"),
    ("Prescription Services",     "Prescription Items"),
    ("Appointments",              "Appointments"),
    ("Prescription Payments",     "Payments"),
    ("Patient Medical Conditions","Patient Conditions"),
};

var summaryTable = new Table()
    .Border(TableBorder.Rounded)
    .AddColumn("[grey]Step[/]")
    .AddColumn(new TableColumn("[grey]Source Count[/]").RightAligned())
    .AddColumn(new TableColumn("[grey]Inserted[/]").RightAligned())
    .AddColumn(new TableColumn("[grey]Skipped[/]").RightAligned())
    .AddColumn("[grey]Notes[/]");

foreach (var (stepName, sourceLabel) in verifyMappings)
{
    var step = stepResults.FirstOrDefault(r => r.StepName == stepName);
    var src = sourceCounts.FirstOrDefault(s => s.TableName == sourceLabel);

    string insertedStr = step != null ? step.Inserted.ToString("N0") : "-";
    string skippedStr = step != null && step.Skipped > 0
        ? $"[yellow]{step.Skipped:N0}[/]"
        : (step?.Skipped ?? 0).ToString("N0");
    string sourceStr = src != null ? src.Count.ToString("N0") : "-";
    string noteStr = step?.Warning != null ? $"[yellow]{Markup.Escape(step.Warning)}[/]" : string.Empty;

    summaryTable.AddRow(stepName, sourceStr, $"[green]{insertedStr}[/]", skippedStr, noteStr);
}

// Legacy Treatments row (no direct source count)
var treatmentStep = stepResults.FirstOrDefault(r => r.StepName == "Legacy Treatments");
if (treatmentStep != null)
{
    summaryTable.AddRow(
        "Legacy Treatments",
        "[grey]synthesized[/]",
        $"[green]{treatmentStep.Inserted:N0}[/]",
        "0",
        treatmentStep.Warning != null ? $"[grey]{Markup.Escape(treatmentStep.Warning)}[/]" : string.Empty);
}

var treatmentSvcStep = stepResults.FirstOrDefault(r => r.StepName == "Treatment Services");
if (treatmentSvcStep != null)
{
    summaryTable.AddRow(
        "Treatment Services",
        "[grey]aggregated[/]",
        $"[green]{treatmentSvcStep.Inserted:N0}[/]",
        "0",
        string.Empty);
}

AnsiConsole.Write(summaryTable);
AnsiConsole.WriteLine();

// Additional diagnostics
using (var conn = db.OpenTargetAsync())
{
    // Orphaned prescriptions (no treatment linked)
    int orphaned = 0;
    try
    {
        orphaned = await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.DentalPrescription WHERE TenantId = @TenantId AND DentalTreatmentId IS NULL",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId));
    }
    catch { }

    // Appointments using default doctor
    int defaultDoctorAppts = 0;
    try
    {
        defaultDoctorAppts = await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.DentalAppointment WHERE TenantId = @TenantId AND DoctorId = @DoctorId",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId),
            new Microsoft.Data.SqlClient.SqlParameter("@DoctorId", config.DefaultDoctorId));
    }
    catch { }

    if (orphaned > 0)
    {
        AnsiConsole.MarkupLine($"[yellow]Note: {orphaned} prescription(s) have no linked treatment (likely due to patient not found).[/]");
    }

    AnsiConsole.MarkupLine($"[grey]Appointments assigned to default doctor ([bold]{config.DefaultDoctorName}[/]): {defaultDoctorAppts:N0}[/]");

    var resultantCounts = new List<(string TableName, int Count)>
    {
        ("MedicalCondition", await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.MedicalCondition WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId))),
        ("DentalService", await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.DentalService WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId))),
        ("DentalPatient", await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.DentalPatient WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId))),
        ("DentalPrescription", await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.DentalPrescription WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId))),
        ("DentalPatientMedicalCondition", await db.ScalarAsync<int>(conn,
            "SELECT COUNT(*) FROM dbo.DentalPatientMedicalCondition WHERE TenantId = @TenantId AND IsDeleted = 0",
            new Microsoft.Data.SqlClient.SqlParameter("@TenantId", config.TenantId)))
    };

    var resultantTable = new Table()
        .Border(TableBorder.Rounded)
        .AddColumn("[grey]Resultant Table[/]")
        .AddColumn(new TableColumn("[grey]Active Count[/]").RightAligned());

    foreach (var row in resultantCounts)
    {
        resultantTable.AddRow(row.TableName, row.Count.ToString("N0"));
    }

    AnsiConsole.Write(new Rule("[bold yellow]Post-Migration Resultant Counts[/]"));
    AnsiConsole.Write(resultantTable);
}

AnsiConsole.WriteLine();
AnsiConsole.MarkupLine("[bold green]Migration complete![/]");
AnsiConsole.MarkupLine($"[grey]Tenant:[/] [bold]{config.TenantName}[/]  [grey]Company:[/] [bold]{selectedCompany.Name}[/]  [grey]Branch:[/] [bold]{selectedBranch.Name}[/]");
AnsiConsole.MarkupLine("[grey]You can re-run this tool safely — all steps are idempotent (NOT EXISTS guards).[/]");
AnsiConsole.WriteLine();
if (ReturnToOperationMenu())
    goto OperationMenu;

return 0;
