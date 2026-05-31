# DentalMigrationTool

An interactive .NET 8 console tool that migrates data from a **DentalChamber** database into a **RecoCRM** tenant.

---

## What it does

The tool guides you through a step-by-step interactive wizard (powered by [Spectre.Console](https://spectreconsole.net/)) that:

1. Asks for SQL Server instance and database names (with sensible defaults).
2. Tests both connections using Windows Authentication / Integrated Security.
3. Looks up the target tenant in RecoCRM by tenancy name.
4. Lets you select the target company and branch.
5. Maps source doctors to RecoCRM employees, with a configurable default.
6. Previews source record counts before committing anything.
7. Executes 9 migration steps in sequence with a live progress display.
8. Prints a side-by-side verification summary (source vs migrated counts).

It also supports tenant data repair mode for medical-condition duplicates:

1. Select a tenant.
2. Choose `Preview duplicate medical conditions (tenant)` to see impact only.
3. Choose `Fix duplicate medical conditions (tenant)` to repoint patient links and soft-delete duplicate condition rows.
4. Review automatic post-fix validation counts.

All steps are **idempotent** — re-running the tool will skip already-migrated records via `NOT EXISTS` guards.

---

## Prerequisites

| Requirement | Detail |
|---|---|
| .NET 8 SDK | https://dotnet.microsoft.com/download/dotnet/8.0 |
| SQL Server | Both databases must be on the **same** SQL Server instance |
| Windows Authentication | The running Windows account must have `db_datareader` on source and `db_datawriter` + `db_datareader` on target |
| RecoCRM schema | Target DB must already have the `dbo.Tenant`, `dbo.Company`, `dbo.Branch`, `dbo.Employee`, and all `dbo.Dental*` tables |

> **No config file required.** All parameters are collected interactively at runtime.

---

## How to run

```bash
cd DentalMigrationTool
dotnet run
```

### Tenant duplicate medical-condition repair (in-app)

1. Run `dotnet run`.
2. Complete connection setup and tenant selection.
3. At **Operation Mode**, choose one:
	- `Preview duplicate medical conditions (tenant)`
	- `Fix duplicate medical conditions (tenant)`
4. In fix mode, confirm the action when prompted.
5. Review result and post-fix duplicate counts shown by the app.

### Publish as a self-contained Windows executable

```bash
dotnet publish -c Release -r win-x64 --self-contained -o ./publish
```

The output will be a single `dental-migration.exe` in `./publish/` — copy it anywhere and run it without needing the .NET runtime installed.

---

## What gets migrated

| Source Table | Target Table | Notes |
|---|---|---|
| `MedicalInfoes` | `MedicalCondition` | IDs preserved |
| `MedicalServices` | `DentalService` | IDs preserved; `Charge` cast from nvarchar |
| `Patients` | `DentalPatient` | Old `Code` stored in `LegacyCode`; new `Code` left NULL |
| `Prescriptions` | `DentalPrescription` | IDs preserved; `VisitDate` = source `Created` |
| `PatientMedicalServices` | `DentalPrescriptionService` | `UnitCharge` looked up from `MedicalServices` |
| `Appointments` | `DentalAppointment` | Doctor mapped per wizard; `PatientName` copied as text |
| `Payments` | `DentalPrescriptionPayment` | `PaymentMethod` defaulted to `Cash` |
| _(synthesized)_ | `DentalTreatment` | One `LEGACY-*` treatment created per patient with prescriptions |
| _(aggregated)_ | `DentalTreatmentService` | Aggregated from `DentalPrescriptionService` per treatment |

---

## What does NOT get migrated

| Data | Reason |
|---|---|
| User accounts / logins | RecoCRM users are managed separately (ASP.NET Identity) |
| Audit history | Source DB has no detailed audit log |
| Images / attachments | Not stored in the source DB |
| Custom settings / configurations | Tenant-specific settings are set up in RecoCRM directly |
| `DentalTreatment.DoctorId` | Prescriptions in DentalChamber are not linked to doctors; left NULL |

---

## Known gaps

- **Appointment patient links** — `DentalChamber.Appointments.PatientNameOrId` stores either a name or a raw ID string. The tool copies it as `PatientName` (plain text) and leaves `DentalPatientId = NULL`. A follow-up SQL pass can attempt to match by name if needed.
- **Doctor assignment on prescriptions** — Source prescriptions do not have a doctor column. All migrated `DentalPrescription` rows have `DoctorId = NULL`. You can update these manually or via a RecoCRM bulk-edit if required.
- **Payment method detail** — All migrated payments default to `Cash`. If the source system had multiple payment methods, these are not distinguished.
- **Charge parsing** — `MedicalServices.Charge` is stored as `nvarchar` in the source. The tool uses `TRY_CAST(... AS FLOAT)` — rows with non-numeric values will migrate with `Charge = NULL`.

---

## Architecture

```
DentalMigrationTool/
├── Program.cs                  # Interactive wizard (top-level statements)
├── Models/
│   ├── MigrationConfig.cs      # All collected parameters
│   └── TenantModels.cs         # Data-transfer records
├── Services/
│   ├── DbService.cs            # ADO.NET wrapper (open connections, query/scalar/nonquery)
│   ├── TenantService.cs        # RecoCRM lookups + source count queries
│   └── MigrationRunner.cs      # 9 migration steps, idempotent SQL
└── DentalMigrationTool.csproj
```

---

## License

MIT — free to use, modify, and distribute.
