using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Dapper;
using Microsoft.Data.SqlClient;
using LmsLinq.Models;
using RepoDb;

internal static class Program
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;
    private static string _connectionString = "";

    private static async Task Main()
    {
        _connectionString = LoadConnectionString();
        // RepoDb's SQL Server provider must be initialized before using BulkUpdateAsync.
        GlobalConfiguration.Setup().UseSqlServer();

        Console.WriteLine("================ PART B - DAPPER REQUESTS ================");
        await D01_CatalogPageAsync();
        await D02_LoginScreenAsync();
        await D03_RegistrarCourseAsync();
        await D04_DeanDashboardAsync();
        await D05_SchedulerPerformanceAsync();
        await D06_SectionsWithCourseAsync();
        await D07_BiggestUnpaidInvoicesAsync();
        await D08_CashierTransactionAsync();
        await D09_Cs101TermStatsAsync();
        await D10_RetireCoursesAsync();

        Console.WriteLine("\n================ PART C - BULK JOB ================");
        await B01_StudentUpdatesBulkJobAsync();
    }

    private static string LoadConnectionString()
    {
        var configPath = Path.Combine(AppContext.BaseDirectory, "appsettings.json");
        if (!File.Exists(configPath))
            throw new FileNotFoundException("appsettings.json was not found beside the executable.", configPath);

        using var document = JsonDocument.Parse(File.ReadAllText(configPath));
        var connectionString = document.RootElement
            .GetProperty("ConnectionStrings")
            .GetProperty("LmsTrainingLab")
            .GetString();

        return string.IsNullOrWhiteSpace(connectionString)
            ? throw new InvalidOperationException("ConnectionStrings:LmsTrainingLab is empty.")
            : connectionString;
    }

    private static async Task<int> GetCurrentTermIdAsync(SqlConnection connection)
    {
        const string sql = """
            SELECT TOP (1) Id
            FROM delivery.AcademicTerms
            WHERE Status = @ActiveTermStatus
            ORDER BY AcademicYear DESC, Id DESC;
            """;
        return await connection.QuerySingleAsync<int>(sql, new { ActiveTermStatus = 1 });
    }

    // D01 - Catalog page
    private static async Task D01_CatalogPageAsync()
    {
        Console.WriteLine("\n// D01 - Catalog page");
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        async Task PrintCoursePageAsync(string? departmentCode, string? titleWord, decimal? minimumHours, int page)
        {
            var filters = new List<string>();
            var parameters = new DynamicParameters();

            if (!string.IsNullOrWhiteSpace(departmentCode))
            {
                filters.Add("d.Code = @DepartmentCode");
                parameters.Add("DepartmentCode", departmentCode);
            }
            if (!string.IsNullOrWhiteSpace(titleWord))
            {
                filters.Add("c.Title LIKE @TitlePattern");
                parameters.Add("TitlePattern", $"%{titleWord}%");
            }
            if (minimumHours.HasValue)
            {
                filters.Add("c.CreditHours >= @MinimumHours");
                parameters.Add("MinimumHours", minimumHours.Value);
            }

            parameters.Add("Offset", (page - 1) * 10);
            parameters.Add("PageSize", 10);

            var whereClause = filters.Count == 0 ? "" : "WHERE " + string.Join(" AND ", filters);
            var sql = $"""
                SELECT c.Code,
                       c.Title,
                       c.CreditHours,
                       d.Name AS DepartmentName
                FROM academic.Courses AS c
                INNER JOIN academic.Departments AS d ON d.Id = c.DepartmentId
                {whereClause}
                ORDER BY c.Title, c.Code
                OFFSET @Offset ROWS FETCH NEXT @PageSize ROWS ONLY;
                """;

            var rows = await connection.QueryAsync<CourseRow>(sql, parameters);
            foreach (var row in rows)
                Console.WriteLine($"{page} | {row.Code} | {row.Title} | {row.CreditHours.ToString(Invariant)} | {row.DepartmentName}");
        }

        Console.WriteLine("Page | Course Code | Course Title | Credit Hours | Department");
        await PrintCoursePageAsync("CS", "data", 3m, 1);
        await PrintCoursePageAsync(null, null, null, 2);
    }

    // D02 - Login screen
    private static async Task D02_LoginScreenAsync()
    {
        Console.WriteLine("\n// D02 - Login screen");
        using var connection = new SqlConnection(_connectionString);
        const string sql = """
            SELECT Id, FirstName, Status
            FROM identity.Users
            WHERE Email = @Email AND IsDeleted = 0;
            """;

        async Task TryLoginAsync(string email)
        {
            var user = await connection.QuerySingleOrDefaultAsync<LoginUser>(sql, new { Email = email });
            Console.WriteLine(user is null ? "wrong e-mail or password" : $"welcome {user.FirstName}");
        }

        // SingleOrDefault is intentional: Email is a unique login key. If duplicate rows exist,
        // QuerySingleOrDefaultAsync exposes the violated uniqueness invariant instead of hiding it.
        // QueryFirstOrDefaultAsync would silently return one row and conceal duplicate e-mail data.
        await TryLoginAsync("staff01@simulation.academy");
        await TryLoginAsync("ghost@simulation.academy");
    }

    // D03 - Registrar: idempotent insert, update and verification
    private static async Task D03_RegistrarCourseAsync()
    {
        Console.WriteLine("\n// D03 - Registrar CS999");
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        const string findDepartmentSql = "SELECT Id FROM academic.Departments WHERE Code = @DepartmentCode;";
        var csDepartmentId = await connection.QuerySingleAsync<int>(findDepartmentSql, new { DepartmentCode = "CS" });

        async Task RunOnceAsync(string runName)
        {
            var existingId = await connection.QueryFirstOrDefaultAsync<int?>(
                "SELECT Id FROM academic.Courses WHERE Code = @Code;",
                new { Code = "CS999" });

            int courseId;
            if (existingId.HasValue)
            {
                courseId = existingId.Value;
                Console.WriteLine($"{runName} | create | CS999 already exists (Id {courseId})");
            }
            else
            {
                const string insertSql = """
                    INSERT INTO academic.Courses
                        (DepartmentId, Code, Title, CreditHours, PassingScore, IsActive, CreatedAtUtc)
                    OUTPUT INSERTED.Id
                    VALUES
                        (@DepartmentId, @Code, @Title, @CreditHours, @PassingScore, @IsActive, SYSUTCDATETIME());
                    """;
                courseId = await connection.ExecuteScalarAsync<int>(insertSql, new
                {
                    DepartmentId = csDepartmentId,
                    Code = "CS999",
                    Title = "Cloud Security",
                    CreditHours = 3m,
                    PassingScore = 60m,
                    IsActive = true
                });
                Console.WriteLine($"{runName} | create | created CS999, Id {courseId}");
            }

            const string updateSql = """
                UPDATE academic.Courses
                SET Title = @Title,
                    CreditHours = @CreditHours
                WHERE Id = @Id
                  AND (Title <> @Title OR CreditHours <> @CreditHours);
                """;
            var changed = await connection.ExecuteAsync(updateSql, new
            {
                Id = courseId,
                Title = "Cloud Security Engineering",
                CreditHours = 4m
            });
            Console.WriteLine(changed == 0
                ? $"{runName} | update | 0 rows updated: already up to date"
                : $"{runName} | update | {changed} row updated");

            var verified = await connection.QuerySingleAsync<CourseVerification>(
                "SELECT Code, Title, CreditHours FROM academic.Courses WHERE Id = @Id;",
                new { Id = courseId });
            Console.WriteLine($"{runName} | verify | {verified.Code} | {verified.Title} | {verified.CreditHours.ToString(Invariant)} h");
        }

        await RunOnceAsync("first");
        await RunOnceAsync("second");
    }

    // D04 - Dean dashboard
    private static async Task D04_DeanDashboardAsync()
    {
        Console.WriteLine("\n// D04 - Dean dashboard");
        using var connection = new SqlConnection(_connectionString);
        const string sql = """
            WITH CurrentTerm AS
            (
                SELECT TOP (1) Id
                FROM delivery.AcademicTerms
                WHERE Status = @ActiveTermStatus
                ORDER BY AcademicYear DESC, Id DESC
            )
            SELECT
                (SELECT COUNT(*)
                 FROM identity.StudentProfiles AS sp
                 INNER JOIN identity.Users AS u ON u.Id = sp.UserId
                 WHERE u.Status = @ActiveUserStatus AND u.IsDeleted = 0) AS ActiveStudents,
                (SELECT COUNT(*)
                 FROM delivery.Sections AS s
                 CROSS JOIN CurrentTerm AS ct
                 WHERE s.TermId = ct.Id AND s.Status = @OpenSectionStatus) AS OpenSections,
                (SELECT COUNT(*)
                 FROM finance.Invoices AS i
                 WHERE i.TotalAmount > i.PaidAmount) AS UnpaidInvoices;
            """;

        var dashboard = await connection.QuerySingleAsync<Dashboard>(sql, new
        {
            ActiveTermStatus = 1,
            ActiveUserStatus = 1,
            OpenSectionStatus = 1
        });

        Console.WriteLine("Active Students | Open Sections | Unpaid Invoices");
        Console.WriteLine($"{dashboard.ActiveStudents} | {dashboard.OpenSections} | {dashboard.UnpaidInvoices}");
    }

    // D05 - Scheduler performance comparison
    private static async Task D05_SchedulerPerformanceAsync()
    {
        Console.WriteLine("\n// D05 - Scheduler N+1 diagnosis and fix");
        using var connection = new SqlConnection(_connectionString);
        // Keep the connection closed here: the original sample lets Dapper open/close it
        // for each command, so the measured old version preserves the supplied behavior.
        var currentTermId = await GetCurrentTermIdAsync(connection);

        // OLD VERSION FROM THE ASSIGNMENT (N+1): one query for sections and then two more
        // queries per section. It scales with the number of sections and incurs repeated
        // network round trips (and repeated query compilation/execution) as the term grows.
        var oldTimer = Stopwatch.StartNew();
        var sections = await connection.QueryAsync<Section>(
            "SELECT * FROM delivery.Sections WHERE TermId = @TermId",
            new { TermId = currentTermId });

        var oldRows = new List<SectionOutput>();
        foreach (var section in sections)
        {
            var course = await connection.QueryFirstAsync<Course>(
                "SELECT * FROM academic.Courses WHERE Id = @Id",
                new { Id = section.CourseId });

            var students = await connection.ExecuteScalarAsync<int>(
                "SELECT COUNT(*) FROM delivery.Enrollments WHERE SectionId = @Id",
                new { Id = section.Id });

            oldRows.Add(new SectionOutput(section.SectionCode, course.Code, course.Title, students));
        }
        oldTimer.Stop();

        // NEW VERSION: a single JOIN + grouped count; LEFT JOIN preserves sections with zero enrollments.
        var newTimer = Stopwatch.StartNew();
        var newRows = (await connection.QueryAsync<SectionOutput>("""
            SELECT s.SectionCode,
                   c.Code AS CourseCode,
                   c.Title AS CourseTitle,
                   COUNT(e.Id) AS Students
            FROM delivery.Sections AS s
            INNER JOIN academic.Courses AS c ON c.Id = s.CourseId
            LEFT JOIN delivery.Enrollments AS e ON e.SectionId = s.Id
            WHERE s.TermId = @TermId
            GROUP BY s.Id, s.SectionCode, c.Code, c.Title
            ORDER BY s.SectionCode;
            """, new { TermId = currentTermId })).ToList();
        newTimer.Stop();

        Console.WriteLine("OLD | Section Code | Course Code | Course Title | Students");
        foreach (var row in oldRows)
            Console.WriteLine($"OLD | {row.SectionCode} | {row.CourseCode} | {row.CourseTitle} | {row.Students}");
        Console.WriteLine($"old took {oldTimer.ElapsedMilliseconds} ms");

        Console.WriteLine("NEW | Section Code | Course Code | Course Title | Students");
        foreach (var row in newRows)
            Console.WriteLine($"NEW | {row.SectionCode} | {row.CourseCode} | {row.CourseTitle} | {row.Students}");
        Console.WriteLine($"new took {newTimer.ElapsedMilliseconds} ms");

        var sameRows = oldRows.OrderBy(row => row.SectionCode)
            .SequenceEqual(newRows.OrderBy(row => row.SectionCode));
        Console.WriteLine($"Old and new row values match: {sameRows}");
    }

    // D06 - All sections, with their Course object filled by multi-mapping
    private static async Task D06_SectionsWithCourseAsync()
    {
        Console.WriteLine("\n// D06 - Sections with Course");
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        var currentTermId = await GetCurrentTermIdAsync(connection);

        const string sql = """
            SELECT
                s.Id, s.CourseId, s.TermId, s.SectionCode, s.Capacity, s.Location, s.CreatedAtUtc, s.DeliveryMode, s.Status,
                c.Id, c.DepartmentId, c.Code, c.Title, c.CreditHours, c.PassingScore, c.IsActive, c.CreatedAtUtc
            FROM delivery.Sections AS s
            INNER JOIN academic.Courses AS c ON c.Id = s.CourseId
            WHERE s.TermId = @TermId
            ORDER BY s.SectionCode;
            """;

        // No splitOn is passed. Dapper's default split column is "Id"; the second Id in
        // the SELECT marks the beginning of the Course segment, so column order is deliberate.
        var sections = await connection.QueryAsync<Section, Course, Section>(
            sql,
            (section, course) =>
            {
                section.Course = course;
                return section;
            },
            new { TermId = currentTermId });

        Console.WriteLine("SectionCode → Course.Title");
        foreach (var section in sections)
            Console.WriteLine($"{section.SectionCode} → {section.Course?.Title}");
    }

    // D07 - Top 10 unpaid invoices with StudentProfile and User objects
    private static async Task D07_BiggestUnpaidInvoicesAsync()
    {
        Console.WriteLine("\n// D07 - Biggest unpaid invoices");
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();
        var currentTermId = await GetCurrentTermIdAsync(connection);

        const string sql = """
            SELECT TOP (10)
                i.Id, i.InvoiceNumber, i.StudentId, i.TermId, i.TotalAmount, i.PaidAmount,
                sp.StudentNumber,
                u.FirstName, u.LastName, u.Email
            FROM finance.Invoices AS i
            INNER JOIN identity.StudentProfiles AS sp ON sp.Id = i.StudentId
            INNER JOIN identity.Users AS u ON u.Id = sp.UserId
            WHERE i.TermId = @TermId
              AND i.TotalAmount > i.PaidAmount
            ORDER BY (i.TotalAmount - i.PaidAmount) DESC, i.InvoiceNumber;
            """;

        // splitOn is explicit because the three mapped objects start at StudentNumber and FirstName.
        var invoices = await connection.QueryAsync<Invoice, StudentProfile, User, Invoice>(
            sql,
            (invoice, student, user) =>
            {
                invoice.Student = student;
                student.User = user;
                return invoice;
            },
            new { TermId = currentTermId },
            splitOn: "StudentNumber,FirstName");

        Console.WriteLine("Invoice Number | Student Number | Student Name | Email | Remaining (EGP)");
        foreach (var invoice in invoices)
            Console.WriteLine($"{invoice.InvoiceNumber} | {invoice.Student.StudentNumber} | {invoice.Student.User.FirstName} {invoice.Student.User.LastName} | {invoice.Student.User.Email} | {(invoice.TotalAmount - invoice.PaidAmount).ToString("N2", Invariant)}");

        // If splitOn is removed, Dapper falls back to Id for both split boundaries. This SELECT
        // contains only the Invoice Id; it has no StudentProfile Id or User Id boundary, so the
        // multi-map cannot correctly construct all three objects and reports a missing split column.
    }

    // D08 - Cashier transaction safety
    private static async Task D08_CashierTransactionAsync()
    {
        Console.WriteLine("\n// D08 - Cashier transaction");
        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        var invoice = await connection.QueryFirstOrDefaultAsync<InvoiceBalance>("""
            SELECT TOP (1) Id, InvoiceNumber, TotalAmount, PaidAmount
            FROM finance.Invoices
            WHERE TotalAmount > PaidAmount
            ORDER BY COALESCE(IssuedAtUtc, CreatedAtUtc), Id;
            """);
        if (invoice is null)
        {
            Console.WriteLine("No unpaid invoice exists; cashier examples were skipped.");
            return;
        }

        var cashMethodId = await connection.QuerySingleAsync<byte>(
            "SELECT Id FROM ref.PaymentMethods WHERE Code = @Code;",
            new { Code = "CASH" });
        var cashierUserId = await connection.QuerySingleAsync<long>("""
            SELECT TOP (1) Id
            FROM identity.Users
            WHERE Email LIKE 'staff%' AND IsDeleted = 0
            ORDER BY Id;
            """);

        async Task<bool> RecordPaymentAsync(decimal amount, string label)
        {
            // Validation happens before opening a transaction or issuing any SQL command.
            if (amount <= 0m)
            {
                Console.WriteLine($"{label} | rejected: amount must be more than 0");
                return false;
            }

            using var transaction = (SqlTransaction)await connection.BeginTransactionAsync();
            try
            {
                const string insertSql = """
                    INSERT INTO finance.Payments
                        (InvoiceId, PaymentMethodId, Amount, CurrencyCode, ExternalReference,
                         PaidAtUtc, CreatedByUserId, CreatedAtUtc, Kind, Status)
                    OUTPUT INSERTED.Id
                    VALUES
                        (@InvoiceId, @PaymentMethodId, @Amount, @CurrencyCode, @ExternalReference,
                         SYSUTCDATETIME(), @CreatedByUserId, SYSUTCDATETIME(), @Kind, @Status);
                    """;
                var paymentId = await connection.ExecuteScalarAsync<long>(insertSql, new
                {
                    InvoiceId = invoice.Id,
                    PaymentMethodId = cashMethodId,
                    Amount = amount,
                    CurrencyCode = "EGP",
                    ExternalReference = (string?)null,
                    CreatedByUserId = cashierUserId,
                    Kind = (byte)1,
                    Status = (byte)2
                }, transaction);

                const string updateSql = """
                    UPDATE finance.Invoices
                    SET PaidAmount = PaidAmount + @Amount
                    WHERE Id = @Id
                      AND TotalAmount - PaidAmount >= @Amount;
                    """;
                var updatedRows = await connection.ExecuteAsync(updateSql, new
                {
                    Id = invoice.Id,
                    Amount = amount
                }, transaction);

                if (updatedRows == 0)
                {
                    await transaction.RollbackAsync();
                    var savedPayments = await connection.ExecuteScalarAsync<int>(
                        "SELECT COUNT(*) FROM finance.Payments WHERE InvoiceId = @InvoiceId;",
                        new { InvoiceId = invoice.Id });
                    Console.WriteLine($"{label} | rolled back: payment is more than the remaining amount (payments still {savedPayments})");
                    return false;
                }

                var currentBalance = await connection.QuerySingleAsync<InvoiceBalance>("""
                    SELECT Id, InvoiceNumber, TotalAmount, PaidAmount
                    FROM finance.Invoices
                    WHERE Id = @Id;
                    """, new { Id = invoice.Id }, transaction);

                if (currentBalance.TotalAmount == currentBalance.PaidAmount)
                {
                    await connection.ExecuteAsync(
                        "UPDATE finance.Invoices SET Status = @PaidStatus WHERE Id = @Id;",
                        new { Id = invoice.Id, PaidStatus = (byte)3 },
                        transaction);
                }

                await transaction.CommitAsync();
                invoice.PaidAmount = currentBalance.PaidAmount;

                if (currentBalance.TotalAmount == currentBalance.PaidAmount)
                    Console.WriteLine($"{label} | payment {paymentId} recorded, invoice {currentBalance.InvoiceNumber} is fully paid");
                else
                    Console.WriteLine($"{label} | payment {paymentId} recorded, remaining {(currentBalance.TotalAmount - currentBalance.PaidAmount).ToString("N2", Invariant)} EGP");

                return true;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        const decimal firstAmount = 500m;
        await RecordPaymentAsync(firstAmount, "pay 500");
        var remainingAfterFirst = invoice.TotalAmount - invoice.PaidAmount;
        await RecordPaymentAsync(remainingAfterFirst + 100m, "pay too much");
        await RecordPaymentAsync(0m, "pay 0");
        var exactRemaining = invoice.TotalAmount - invoice.PaidAmount;
        await RecordPaymentAsync(exactRemaining, "pay the rest");
    }

    // D09 - CS101 per-term statistics
    private static async Task D09_Cs101TermStatsAsync()
    {
        Console.WriteLine("\n// D09 - CS101 term statistics");
        using var connection = new SqlConnection(_connectionString);
        const string sql = """
            SELECT
                t.TermCode,
                COUNT(*) AS Enrolled,
                SUM(CASE WHEN es.Code = @CompletedCode THEN 1 ELSE 0 END) AS Completed,
                SUM(CASE WHEN es.Code = @FailedCode THEN 1 ELSE 0 END) AS Failed,
                AVG(CAST(e.FinalScore AS decimal(10, 2))) AS AverageScore
            FROM delivery.Enrollments AS e
            INNER JOIN delivery.Sections AS s ON s.Id = e.SectionId
            INNER JOIN academic.Courses AS c ON c.Id = s.CourseId
            INNER JOIN delivery.AcademicTerms AS t ON t.Id = s.TermId
            INNER JOIN ref.EnrollmentStatuses AS es ON es.Id = e.EnrollmentStatusId
            WHERE c.Code = @CourseCode
            GROUP BY t.TermCode, t.Id
            HAVING COUNT(*) >= @MinimumEnrollments
            ORDER BY t.Id;
            """;

        var rows = await connection.QueryAsync<TermStats>(sql, new
        {
            CourseCode = "CS101",
            CompletedCode = "COMPLETED",
            FailedCode = "FAILED",
            MinimumEnrollments = 20
        });

        Console.WriteLine("Term | Enrolled | Completed | Failed | Average Score");
        foreach (var row in rows)
            Console.WriteLine($"{row.TermCode} | {row.Enrolled} | {row.Completed} | {row.Failed} | {row.AverageScore?.ToString("F2", Invariant) ?? "N/A"}");
    }

    // D10 - Retire courses idempotently
    private static async Task D10_RetireCoursesAsync()
    {
        Console.WriteLine("\n// D10 - Retire courses");
        using var connection = new SqlConnection(_connectionString);
        string[] codes = ["CS999", "OLD101", "OLD102"];

        const string sql = """
            UPDATE academic.Courses
            SET IsActive = 0
            WHERE Code IN @Codes
              AND IsActive = 1;
            """;

        var firstRun = await connection.ExecuteAsync(sql, new { Codes = codes });
        var secondRun = await connection.ExecuteAsync(sql, new { Codes = codes });
        Console.WriteLine(firstRun == 1
            ? "first | 1 course retired"
            : $"first | {firstRun} courses retired");
        Console.WriteLine(secondRun == 1
            ? "second | 1 course retired"
            : $"second | {secondRun} courses retired");
    }

    // B01 - Bulk-update student records from the provided Excel workbook
    private static async Task B01_StudentUpdatesBulkJobAsync()
    {
        Console.WriteLine("\n// B01 - Student updates bulk job");
        var workbookPath = LocateStudentWorkbook();
        if (!File.Exists(workbookPath))
            throw new FileNotFoundException(
                "Place the assignment workbook at LmsLinq/student-updates.xlsx before running B01.",
                workbookPath);

        using var workbook = new XLWorkbook(workbookPath);
        var studentsSheet = workbook.Worksheet("Students");
        var headerRow = studentsSheet.FirstRowUsed()?.RowNumber()
            ?? throw new InvalidDataException("The Students worksheet is empty.");
        var lastRow = studentsSheet.LastRowUsed()?.RowNumber() ?? headerRow;
        var columns = ReadHeaderColumns(studentsSheet.Row(headerRow));

        var studentNumberColumn = GetRequiredColumn(columns, "StudentNumber");
        var gpaColumn = GetRequiredColumn(columns, "CurrentGpa");
        var phoneColumn = GetRequiredColumn(columns, "EmergencyContactPhone");

        using var connection = new SqlConnection(_connectionString);
        await connection.OpenAsync();

        // One read obtains all 200k+ student numbers and their current GPA values.
        // HashSet is used for constant-time unknown-number checks; the dictionary preserves
        // the current GPA when an Excel GPA cell is empty.
        var existingRows = (await connection.QueryAsync<StudentDbState>("""
            SELECT StudentNumber, CurrentGpa
            FROM identity.StudentProfiles;
            """)).ToList();
        var existingByNumber = existingRows.ToDictionary(
            row => row.StudentNumber,
            row => row,
            StringComparer.OrdinalIgnoreCase);
        var existingStudentNumbers = existingRows
            .Select(row => row.StudentNumber)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rowsInFile = Math.Max(0, lastRow - headerRow);
        var rejectedUnknown = 0;
        var rejectedInvalidGpa = 0;
        var duplicatesRemoved = 0;
        var updatesByStudent = new Dictionary<string, StudentUpdate>(StringComparer.OrdinalIgnoreCase);

        for (var rowNumber = headerRow + 1; rowNumber <= lastRow; rowNumber++)
        {
            var worksheetRow = studentsSheet.Row(rowNumber);
            var studentNumber = worksheetRow.Cell(studentNumberColumn).GetFormattedString().Trim();
            var gpaCell = worksheetRow.Cell(gpaColumn);
            var gpaText = gpaCell.GetFormattedString().Trim();

            if (string.IsNullOrWhiteSpace(studentNumber) || !existingStudentNumbers.Contains(studentNumber))
            {
                rejectedUnknown++;
                Console.WriteLine($"Rejected Excel row {rowNumber}: unknown StudentNumber '{studentNumber}'.");
                continue;
            }

            decimal? newGpa = null;
            if (!string.IsNullOrWhiteSpace(gpaText))
            {
                if (!decimal.TryParse(gpaText, NumberStyles.Number, Invariant, out var parsedGpa)
                    && !decimal.TryParse(gpaText, NumberStyles.Number, CultureInfo.CurrentCulture, out parsedGpa))
                {
                    rejectedInvalidGpa++;
                    Console.WriteLine($"Rejected Excel row {rowNumber}: CurrentGpa is not numeric.");
                    continue;
                }

                if (parsedGpa < 0m || parsedGpa > 4m)
                {
                    rejectedInvalidGpa++;
                    Console.WriteLine($"Rejected Excel row {rowNumber}: CurrentGpa must be between 0 and 4.");
                    continue;
                }
                newGpa = parsedGpa;
            }
            else
            {
                newGpa = existingByNumber[studentNumber].CurrentGpa;
            }

            // Empty phone is deliberately saved as NULL. A later valid duplicate replaces
            // the earlier valid row; invalid later rows do not replace a valid earlier row.
            var phoneText = worksheetRow.Cell(phoneColumn).GetFormattedString().Trim();
            var update = new StudentUpdate
            {
                StudentNumber = studentNumber,
                CurrentGpa = newGpa,
                EmergencyContactPhone = string.IsNullOrWhiteSpace(phoneText) ? null : phoneText
            };

            if (updatesByStudent.ContainsKey(studentNumber))
                duplicatesRemoved++;
            updatesByStudent[studentNumber] = update;
        }

        var updates = updatesByStudent.Values.ToList();
        var rejected = rejectedUnknown + rejectedInvalidGpa;
        var sentToDatabase = updates.Count;
        int updatedInDatabase;

        using (var transaction = (SqlTransaction)await connection.BeginTransactionAsync())
        {
            try
            {
                // Exactly one RepoDb bulk update, matched by StudentNumber, within one transaction.
                updatedInDatabase = await connection.BulkUpdateAsync(
                    "identity.StudentProfiles",
                    updates,
                    qualifiers: Field.From("StudentNumber"),
                    transaction: transaction);
                await transaction.CommitAsync();
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        var report = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["Rows in file"] = rowsInFile.ToString("N0", Invariant),
            ["Rejected"] = $"{rejected.ToString("N0", Invariant)} ({rejectedUnknown} unknown student number, {rejectedInvalidGpa} invalid GPA)",
            ["Duplicates removed"] = duplicatesRemoved.ToString("N0", Invariant),
            ["Sent to database"] = sentToDatabase.ToString("N0", Invariant),
            ["Updated in database"] = updatedInDatabase.ToString("N0", Invariant)
        };

        foreach (var line in report)
            Console.WriteLine($"{line.Key} | {line.Value}");

        // Compare the five calculated values with the AnswerKey worksheet (Line / Value columns).
        var answerKeySheet = workbook.Worksheets.FirstOrDefault(sheet =>
            string.Equals(sheet.Name, "AnswerKey", StringComparison.OrdinalIgnoreCase));
        if (answerKeySheet is null)
        {
            Console.WriteLine("AnswerKey worksheet was not found; report comparison could not be performed.");
            return;
        }

        var answerHeaderRow = answerKeySheet.FirstRowUsed()?.RowNumber();
        if (!answerHeaderRow.HasValue)
        {
            Console.WriteLine("AnswerKey worksheet is empty; report comparison could not be performed.");
            return;
        }

        var answerColumns = ReadHeaderColumns(answerKeySheet.Row(answerHeaderRow.Value));
        var lineColumn = GetRequiredColumn(answerColumns, "Line");
        var valueColumn = GetRequiredColumn(answerColumns, "Value");
        var expected = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var answerLastRow = answerKeySheet.LastRowUsed()?.RowNumber() ?? answerHeaderRow.Value;
        for (var rowNumber = answerHeaderRow.Value + 1; rowNumber <= answerLastRow; rowNumber++)
        {
            var key = answerKeySheet.Row(rowNumber).Cell(lineColumn).GetString().Trim();
            var value = answerKeySheet.Row(rowNumber).Cell(valueColumn).GetFormattedString().Trim();
            if (!string.IsNullOrWhiteSpace(key))
                expected[key] = value;
        }

        Console.WriteLine("AnswerKey comparison:");
        foreach (var item in report)
        {
            if (!expected.TryGetValue(item.Key, out var expectedValue))
            {
                Console.WriteLine($"{item.Key} | AnswerKey entry missing");
                continue;
            }

            var normalizedActual = NormalizeAnswerValue(item.Value);
            var normalizedExpected = NormalizeAnswerValue(expectedValue);
            Console.WriteLine($"{item.Key} | {(normalizedActual == normalizedExpected ? "MATCH" : "MISMATCH")} | actual={item.Value} | expected={expectedValue}");
        }
    }

    private static string LocateStudentWorkbook()
    {
        var currentDirectoryCandidate = Path.GetFullPath(Path.Combine(
            Directory.GetCurrentDirectory(), "LmsLinq", "student-updates.xlsx"));
        if (File.Exists(currentDirectoryCandidate))
            return currentDirectoryCandidate;

        return Path.GetFullPath(Path.Combine(
            AppContext.BaseDirectory, "..", "..", "..", "..", "LmsLinq", "student-updates.xlsx"));
    }

    private static Dictionary<string, int> ReadHeaderColumns(IXLRow headerRow)
    {
        return headerRow.CellsUsed()
            .ToDictionary(
                cell => cell.GetString().Trim(),
                cell => cell.Address.ColumnNumber,
                StringComparer.OrdinalIgnoreCase);
    }

    private static int GetRequiredColumn(IReadOnlyDictionary<string, int> columns, string name)
    {
        return columns.TryGetValue(name, out var column)
            ? column
            : throw new InvalidDataException($"Required Excel column '{name}' was not found.");
    }

    private static string NormalizeAnswerValue(string value)
        => new string(value.Where(character => !char.IsWhiteSpace(character) && character != ',').ToArray())
            .Replace("EGP", "", StringComparison.OrdinalIgnoreCase);

    private sealed class CourseRow
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public decimal CreditHours { get; set; }
        public string DepartmentName { get; set; } = "";
    }

    private sealed class LoginUser
    {
        public long Id { get; set; }
        public string FirstName { get; set; } = "";
        public byte Status { get; set; }
    }

    private sealed class CourseVerification
    {
        public string Code { get; set; } = "";
        public string Title { get; set; } = "";
        public decimal CreditHours { get; set; }
    }

    private sealed class Dashboard
    {
        public int ActiveStudents { get; set; }
        public int OpenSections { get; set; }
        public int UnpaidInvoices { get; set; }
    }

    private sealed record SectionOutput(string SectionCode, string CourseCode, string CourseTitle, int Students);

    private sealed class InvoiceBalance
    {
        public long Id { get; set; }
        public string InvoiceNumber { get; set; } = "";
        public decimal TotalAmount { get; set; }
        public decimal PaidAmount { get; set; }
    }

    private sealed class TermStats
    {
        public string TermCode { get; set; } = "";
        public int Enrolled { get; set; }
        public int Completed { get; set; }
        public int Failed { get; set; }
        public decimal? AverageScore { get; set; }
    }

    private sealed class StudentDbState
    {
        public string StudentNumber { get; set; } = "";
        public decimal? CurrentGpa { get; set; }
    }

    private sealed class StudentUpdate
    {
        public string StudentNumber { get; set; } = "";
        public decimal? CurrentGpa { get; set; }
        public string? EmergencyContactPhone { get; set; }
    }
}
