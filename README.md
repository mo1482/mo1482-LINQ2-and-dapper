# LINQ & Dapper Assignment — completed source files

This package contains the completed answer code for all 31 numbered requirements:

- **Part A:** Q01–Q20 in `LmsLinq/Program.cs`.
- **Part B:** D01–D10 in `LmsDapper/Program.cs`.
- **Part C:** B01 Excel validation + one RepoDb bulk update in `LmsDapper/Program.cs`.

## Important: restore the official starter files first

The LINQ assignment is explicitly based on the official deterministic LMS seed. The uploaded PDF does not include the model/seeder source, and this package does not replace those with fabricated models or data.

1. In your assignment repository, pull the latest class repository: `https://github.com/SimulationEG/codes`.
2. Copy the official `5- LINQ/LmsLinq/` folder, `LmsLinq.sln`, `LmsLinq.slnx`, `global.json`, and `README.md` into your assignment repository (do not copy `.git`).
3. Merge this package into the repository root. **Overwrite** the official starter `LmsLinq/Program.cs` with the supplied `LmsLinq/Program.cs`.
4. Keep every original file under `LmsLinq/Models/` and `LmsLinq/Data/` unchanged.
5. Ensure the provided `student-updates.xlsx` file is located at `LmsLinq/student-updates.xlsx`.
6. From the repository root, run `powershell -ExecutionPolicy Bypass -File .\setup.ps1` to add the Dapper project, restore packages, and build; or run the commands below manually.

Manual commands:

```powershell
dotnet sln LmsLinq.sln add LmsDapper/LmsDapper.csproj
dotnet restore LmsLinq.sln
dotnet build LmsLinq.sln -c Release
```

## Run

Run LINQ from the repository root:

```powershell
dotnet run --project LmsLinq -c Release
```

Run the Dapper + bulk console application from the repository root:

```powershell
dotnet run --project LmsDapper -c Release
```

The Dapper application performs D01–D10 and then B01. D03, D08 and D10 intentionally modify database rows as requested by the assignment. For the cashier test, D08 uses the oldest unpaid invoice and commits the valid payments while rolling back the overpayment attempt.

## SQL Server connection

Edit `LmsDapper/appsettings.json`. The checked-in value uses Windows Integrated Security and contains no password:

```json
{
  "ConnectionStrings": {
    "LmsTrainingLab": "Server=.;Database=LmsTrainingLab;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=True"
  }
}
```

Change `Server=.` to your SQL Server instance if needed (for example `localhost\\SQLEXPRESS` or `(localdb)\\MSSQLLocalDB`). Do not put credentials/passwords in source control.

## Database naming assumptions to verify

The PDF names the schemas and examples but says to check the actual database before using them. The SQL in `LmsDapper/Program.cs` follows the model-folder names, for example:

- `academic.Courses`, `academic.Departments`
- `delivery.Sections`, `delivery.Enrollments`, `delivery.AcademicTerms`
- `finance.Invoices`, `finance.Payments`
- `identity.Users`, `identity.StudentProfiles`
- `ref.EnrollmentStatuses`, `ref.PaymentMethods`

If your installed `LmsTrainingLab` uses a different table name, update that identifier to match the database. All user-supplied values remain SQL parameters; only fixed SQL clauses are composed dynamically in D01.

## Bulk job behavior

B01 reads `Students` and `AnswerKey` worksheets. It trims student numbers; rejects unknown students and invalid GPAs; reads the existing student numbers once into a `HashSet`; keeps the existing GPA for an empty GPA cell; writes `NULL` for an empty phone; keeps the last valid duplicate row; and performs one transactional `BulkUpdateAsync` matched on `StudentNumber`.

Expected AnswerKey counts from the assignment are:

| Line | Expected |
|---|---:|
| Rows in file | 203,537 |
| Rejected | 8 (5 unknown student number, 3 invalid GPA) |
| Duplicates removed | 6 |
| Sent to database | 203,523 |
| Updated in database | 203,523 |

## Accuracy and validation notes

- Q01–Q20 use the required LINQ operators shown in each assignment card (including .NET 9 and .NET 10 APIs).
- D01–D10 use the Dapper methods/transaction/multi-mapping patterns requested by the PDF.
- B01 uses the required ClosedXML and RepoDb bulk-update approach.
- Actual Dapper values come from your local `LmsTrainingLab` database; they cannot be hard-coded from the PDF.
- Actual B01 values depend on the supplied workbook.


## Local verification status

The source was reviewed against the numbered requirements and the official LMS model/seed files. This workspace does not have the .NET SDK, SQL Server `LmsTrainingLab`, or the class Excel workbook mounted, so a real `dotnet build`, database execution, and B01 AnswerKey comparison could not be run here. Do those checks locally after merging the official starter project and workbook. `SQL-SCHEMA-CHECK.sql` is included to verify the assumed SQL identifiers before running the Dapper program.
