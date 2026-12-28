using System.Globalization;
using LmsLinq.Data;
using LmsLinq.Models;

// The starter project (Models + Data + Seed) is supplied by Simulation Academy.
// Keep the deterministic seed exactly as required by the assignment.
var db = LmsDb.CreateSeeded(seed: 42);
var culture = CultureInfo.InvariantCulture;

Console.WriteLine("================ PART A - LINQ REQUESTS ================");

// Q01 - Course designer
var q01 = db.CourseList
    .Where(course => course.Department.Code == "AI"
        && course.IsActive
        && course.CreditHours >= 3
        && course.Modules.Any(module => module.IsPublished))
    .Select(course => new
    {
        CourseCode = course.Code,
        CourseTitle = course.Title,
        course.CreditHours,
        PublishedModules = course.Modules.Count(module => module.IsPublished)
    })
    .OrderByDescending(course => course.CreditHours)
    .ThenBy(course => course.CourseTitle);

Console.WriteLine("\n// Q01 | Course Code | Course Title | Credit Hours | Published Modules");
foreach (var row in q01)
    Console.WriteLine($"{row.CourseCode} | {row.CourseTitle} | {row.CreditHours.ToString(culture)} | {row.PublishedModules}");

// Q02 - Head of CS department
// SelectMany uses result selectors at both flattening stages; Distinct avoids double-counting
// an instructor/course or instructor/section pair if duplicate relationship rows exist.
var q02 = db.DepartmentList
    .Where(department => department.Code == "CS")
    .SelectMany(
        department => department.Courses,
        (department, course) => course)
    .SelectMany(
        course => course.Sections.Where(section => section.Term.TermCode == "2026-SPRING"),
        (course, section) => new { Course = course, Section = section })
    .SelectMany(
        item => item.Section.Instructors,
        (item, assignment) => new
        {
            Instructor = assignment.Instructor,
            CourseId = item.Course.Id,
            SectionId = item.Section.Id
        })
    .GroupBy(item => item.Instructor.Id)
    .Select(instructorGroup => new
    {
        Instructor = instructorGroup.First().Instructor,
        Sections = instructorGroup.Select(item => item.SectionId).Distinct().Count(),
        DifferentCourses = instructorGroup.Select(item => item.CourseId).Distinct().Count()
    })
    .OrderByDescending(item => item.Sections)
    .ThenBy(item => item.Instructor.User.FirstName)
    .ThenBy(item => item.Instructor.User.LastName);

Console.WriteLine("\n// Q02 | Instructor | Academic Title | Sections | Different Courses");
foreach (var row in q02)
    Console.WriteLine($"{row.Instructor.User.FirstName} {row.Instructor.User.LastName} | {row.Instructor.AcademicTitle} | {row.Sections} | {row.DifferentCourses}");

// Q03 - Quality office
var q03 = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => new
    {
        TermId = enrollment.Section.Term.Id,
        Term = enrollment.Section.Term.TermCode,
        Department = enrollment.Section.Course.Department.Code
    })
    .Select(enrollmentGroup => new
    {
        enrollmentGroup.Key.TermId,
        enrollmentGroup.Key.Term,
        enrollmentGroup.Key.Department,
        Graded = enrollmentGroup.Count(),
        AverageScore = enrollmentGroup.Average(enrollment => enrollment.FinalScore!.Value)
    })
    .Where(row => row.Graded >= 50)
    .OrderBy(row => row.TermId)
    .ThenByDescending(row => row.AverageScore)
    .ThenBy(row => row.Department);

Console.WriteLine("\n// Q03 | Term | Department | Graded | Average Score");
foreach (var row in q03)
    Console.WriteLine($"{row.Term} | {row.Department} | {row.Graded} | {row.AverageScore.ToString("F2", culture)}");

// Q04 - CFO
// AggregateBy (.NET 9) accumulates invoice count and outstanding balance per student.
var q04Aggregates = db.InvoiceList.AggregateBy(
    invoice => invoice.StudentId,
    (Invoices: 0, Owed: 0m),
    (aggregate, invoice) => (
        Invoices: aggregate.Invoices + 1,
        Owed: aggregate.Owed + invoice.TotalAmount - invoice.PaidAmount));

var q04 = q04Aggregates
    .Where(aggregate => aggregate.Value.Owed > 15_000m)
    .Select(aggregate => new
    {
        Student = db.StudentList.Single(student => student.Id == aggregate.Key),
        aggregate.Value.Invoices,
        aggregate.Value.Owed
    })
    .OrderByDescending(row => row.Owed)
    .ThenBy(row => row.Student.StudentNumber);

Console.WriteLine("\n// Q04 | Student Number | Student Name | Invoices | Owed (EGP)");
foreach (var row in q04)
    Console.WriteLine($"{row.Student.StudentNumber} | {row.Student.User.FirstName} {row.Student.User.LastName} | {row.Invoices} | {row.Owed.ToString("N0", culture)}");

// Q05 - Finance
// LeftJoin (.NET 10) preserves terms even when there is no matching invoice.
var q05 = db.AcademicTermList
    .OrderBy(term => term.Id)
    .LeftJoin(
        db.InvoiceList,
        term => term.Id,
        invoice => invoice.TermId,
        (term, invoice) => new { Term = term, Invoice = invoice })
    .GroupBy(item => item.Term)
    .Select(termGroup => new
    {
        TermId = termGroup.Key.Id,
        Term = termGroup.Key.TermCode,
        Invoices = termGroup.Count(item => item.Invoice is not null),
        Billed = termGroup.Sum(item => item.Invoice?.TotalAmount ?? 0m),
        Collected = termGroup.Sum(item => item.Invoice?.PaidAmount ?? 0m)
    })
    .OrderBy(row => row.TermId);

Console.WriteLine("\n// Q05 | Term | Invoices | Billed (EGP) | Collected (EGP)");
foreach (var row in q05)
    Console.WriteLine($"{row.Term} | {row.Invoices} | {row.Billed.ToString("N0", culture)} | {row.Collected.ToString("N0", culture)}");

// Q06 - Academic advisor
var q06 = db.EnrollmentList
    .Where(failedEnrollment => failedEnrollment.EnrollmentStatus.Code == "FAILED")
    .SelectMany(
        failedEnrollment => db.EnrollmentList.Where(passedEnrollment =>
            passedEnrollment.StudentId == failedEnrollment.StudentId
            && passedEnrollment.Section.CourseId == failedEnrollment.Section.CourseId
            && passedEnrollment.Section.TermId > failedEnrollment.Section.TermId
            && passedEnrollment.EnrollmentStatus.Code == "COMPLETED"
            && passedEnrollment.FinalScore.HasValue
            && passedEnrollment.FinalScore.Value >= passedEnrollment.Section.Course.PassingScore),
        (failedEnrollment, passedEnrollment) => new
        {
            FailedEnrollment = failedEnrollment,
            PassedEnrollment = passedEnrollment
        })
    .Select(item => new
    {
        StudentNumber = item.FailedEnrollment.Student.StudentNumber,
        CourseCode = item.FailedEnrollment.Section.Course.Code,
        FailedIn = item.FailedEnrollment.Section.Term.TermCode,
        PassedIn = item.PassedEnrollment.Section.Term.TermCode,
        PassingScore = item.PassedEnrollment.FinalScore!.Value
    })
    .OrderBy(row => row.StudentNumber)
    .ThenBy(row => row.CourseCode)
    .ThenBy(row => row.FailedIn);

Console.WriteLine("\n// Q06 | Student Number | Course Code | Failed In | Passed In | Passing Score");
foreach (var row in q06)
    Console.WriteLine($"{row.StudentNumber} | {row.CourseCode} | {row.FailedIn} | {row.PassedIn} | {row.PassingScore.ToString("F2", culture)}");

// Q07 - Academic advisor
var q07Student = db.StudentList.Single(student => student.StudentNumber == "S202000001");
var q07Membership = q07Student.Memberships
    .Where(membership => membership.IsActive && !membership.IsDeleted && membership.Program.IsActive && !membership.Program.IsDeleted)
    .OrderByDescending(membership => membership.JoinedAtUtc)
    .FirstOrDefault();

Console.WriteLine("\n// Q07 | Recommended Term | Course Code | Course Title");
if (q07Membership is null)
{
    Console.WriteLine("No active program membership found for S202000001.");
}
else
{
    var completedCourseIds = q07Student.Enrollments
        .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED"
            && enrollment.FinalScore.HasValue
            && enrollment.FinalScore.Value >= enrollment.Section.Course.PassingScore)
        .Select(enrollment => enrollment.Section.CourseId)
        .ToHashSet();

    var q07 = q07Membership.Program.ProgramCourses
        .Where(programCourse => programCourse.IsRequired)
        .ExceptBy(completedCourseIds, programCourse => programCourse.CourseId)
        .OrderBy(programCourse => programCourse.RecommendedTerm ?? byte.MaxValue)
        .ThenBy(programCourse => programCourse.Course.Code);

    foreach (var row in q07)
        Console.WriteLine($"{row.RecommendedTerm?.ToString(culture) ?? ""} | {row.Course.Code} | {row.Course.Title}");
}

// Q08 - Registrar
var q08BusiestSection = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .MaxBy(section => section.Enrollments.Count(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED"));

Console.WriteLine("\n// Q08 | Section | Role | Email");
if (q08BusiestSection is not null)
{
    var instructorContacts = q08BusiestSection.Instructors
        .OrderByDescending(assignment => assignment.IsPrimary)
        .Select(assignment => new
        {
            Section = q08BusiestSection.SectionCode,
            Role = "Instructor",
            Email = assignment.Instructor.User.Email
        });

    var studentContacts = q08BusiestSection.Enrollments
        .Where(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")
        .Select(enrollment => new
        {
            Section = q08BusiestSection.SectionCode,
            Role = "Student",
            Email = enrollment.Student.User.Email
        });

    foreach (var contact in instructorContacts
        .UnionBy(studentContacts, contact => contact.Email, StringComparer.OrdinalIgnoreCase))
        Console.WriteLine($"{contact.Section} | {contact.Role} | {contact.Email}");
}

// Q09 - Registrar
// The lookup key is the requested composite tuple: (student, course).
var q09PassedLookup = db.EnrollmentList
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "COMPLETED" && enrollment.FinalScore.HasValue)
    .ToLookup(enrollment => (StudentId: enrollment.StudentId, CourseId: enrollment.Section.CourseId));

var q09 = db.EnrollmentList
    .Where(enrollment => enrollment.Section.Term.TermCode == "2026-SPRING"
        && enrollment.Section.Course.Department.Code == "CS"
        && enrollment.EnrollmentStatus.CountsTowardCapacity)
    .SelectMany(
        enrollment => enrollment.Section.Course.Prerequisites,
        (enrollment, prerequisite) => new { Enrollment = enrollment, Prerequisite = prerequisite })
    .Where(item => !q09PassedLookup[(item.Enrollment.StudentId, item.Prerequisite.PrerequisiteCourseId)]
        .Any(passedEnrollment => passedEnrollment.FinalScore!.Value >= item.Prerequisite.MinimumGradePercent))
    .Select(item => new
    {
        StudentNumber = item.Enrollment.Student.StudentNumber,
        EnrolledCourse = item.Enrollment.Section.Course.Code,
        MissingPrerequisite = item.Prerequisite.PrerequisiteCourse.Code,
        MinimumGrade = item.Prerequisite.MinimumGradePercent
    })
    .OrderBy(row => row.StudentNumber)
    .ThenBy(row => row.EnrolledCourse);

Console.WriteLine("\n// Q09 | Student Number | Enrolled Course | Missing Prerequisite | Minimum Grade");
foreach (var row in q09)
    Console.WriteLine($"{row.StudentNumber} | {row.EnrolledCourse} | {row.MissingPrerequisite} | {row.MinimumGrade.ToString("0.##", culture)}");

// Q10 - Registrar
var q10Sections = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING")
    .ToDictionary(
        section => section.Id,
        section => new
        {
            Section = section,
            Enrolled = section.Enrollments.Count(enrollment => enrollment.EnrollmentStatus.CountsTowardCapacity)
        });

var q10 = q10Sections.Values
    .Where(item => item.Enrolled > item.Section.Capacity)
    .Select(item => new
    {
        Section = item.Section.SectionCode,
        CourseCode = item.Section.Course.Code,
        Capacity = item.Section.Capacity,
        item.Enrolled,
        OverBy = item.Enrolled - item.Section.Capacity
    })
    .OrderByDescending(row => row.OverBy)
    .ThenBy(row => row.Section);

Console.WriteLine("\n// Q10 | Section | Course Code | Capacity | Enrolled | Over By");
foreach (var row in q10)
    Console.WriteLine($"{row.Section} | {row.CourseCode} | {row.Capacity} | {row.Enrolled} | {row.OverBy}");

// Q11 - Dean
var q11Counts = db.EnrollmentList
    .Where(enrollment => enrollment.Section.Term.TermCode == "2025-SPRING"
        && enrollment.Section.Course.Department.Code == "CS"
        && enrollment.FinalGrade is not null)
    .CountBy(enrollment => enrollment.FinalGrade!)
    .ToArray();
var q11Total = q11Counts.Sum(item => item.Value);
var q11GradeOrder = new[] { "A", "A-", "B+", "B", "C+", "C", "D", "F" };
var q11 = q11Counts
    .Select(item => new
    {
        Grade = item.Key,
        Students = item.Value,
        Percent = q11Total == 0 ? 0m : item.Value * 100m / q11Total
    })
    .OrderByDescending(row => row.Students)
    .ThenBy(row => Array.IndexOf(q11GradeOrder, row.Grade) < 0 ? int.MaxValue : Array.IndexOf(q11GradeOrder, row.Grade));

Console.WriteLine("\n// Q11 | Grade | Students | Percent");
foreach (var row in q11)
    Console.WriteLine($"{row.Grade} | {row.Students} | {row.Percent.ToString("F1", culture)}%");

// Q12 - Program coordinator
var q12 = db.ProgramList
    .Where(program => program.IsActive && !program.IsDeleted)
    .Select(program => new
    {
        ProgramCode = program.Code,
        StudyPath = program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired)
            .OrderBy(programCourse => programCourse.RecommendedTerm ?? byte.MaxValue)
            .ThenBy(programCourse => programCourse.Course.Code)
            .Take(5)
            .Select(programCourse => programCourse.Course.Code)
            .Aggregate("", (path, courseCode) => path.Length == 0 ? courseCode : $"{path} → {courseCode}")
    })
    .OrderBy(row => row.ProgramCode);

Console.WriteLine("\n// Q12 | Program Code | Study Path");
foreach (var row in q12)
    Console.WriteLine($"{row.ProgramCode} | {row.StudyPath}");

// Q13 - Scheduler
var q13 = db.CourseList
    .Where(course => course.Department.Code == "CS")
    .Select(course => new
    {
        Course = course,
        Sections = course.Sections
            .Where(section => section.Term.TermCode == "2026-SPRING")
            .Select(section => new
            {
                Section = section,
                Students = section.Enrollments.Count()
            })
            .ToArray()
    })
    .Where(item => item.Sections.Length > 1)
    .Select(item => new
    {
        CourseCode = item.Course.Code,
        Busiest = item.Sections.MaxBy(section => section.Students)!,
        Quietest = item.Sections.MinBy(section => section.Students)!
    })
    .OrderBy(row => row.CourseCode);

Console.WriteLine("\n// Q13 | Course Code | Busiest Section | Students | Quietest Section | Students");
foreach (var row in q13)
    Console.WriteLine($"{row.CourseCode} | {row.Busiest.Section.SectionCode} | {row.Busiest.Students} | {row.Quietest.Section.SectionCode} | {row.Quietest.Students}");

// Q14 - Exam office
var q14Students = db.SectionList
    .Where(section => section.Term.TermCode == "2026-SPRING" && section.Course.Code == "CS101")
    .SelectMany(section => section.Enrollments)
    .Where(enrollment => enrollment.EnrollmentStatus.Code == "ENROLLED")
    .OrderBy(enrollment => enrollment.Student.User.LastName)
    .ThenBy(enrollment => enrollment.Student.User.FirstName)
    .ThenBy(enrollment => enrollment.Student.StudentNumber)
    .Select(enrollment => enrollment.Student)
    .ToArray();

Console.WriteLine("\n// Q14 | Hall | Seats Used | First Student | Last Student");
var q14Halls = q14Students.Chunk(40).Select((students, index) => new
{
    Hall = $"Hall {index + 1}",
    SeatsUsed = students.Length,
    FirstStudent = students[0].StudentNumber,
    LastStudent = students[^1].StudentNumber
});
foreach (var row in q14Halls)
    Console.WriteLine($"{row.Hall} | {row.SeatsUsed} | {row.FirstStudent} | {row.LastStudent}");

// Q15 - Student affairs
var q15Leaderboard = db.StudentList
    .Where(student => student.CurrentGpa.HasValue)
    .OrderByDescending(student => student.CurrentGpa)
    .ThenBy(student => student.StudentNumber)
    .Index()
    .ToArray();

Console.WriteLine("\n// Q15 | Rank | Student Number | Student Name | GPA");
foreach (var indexedStudent in q15Leaderboard.Skip(20).Take(10))
{
    var student = indexedStudent.Value;
    Console.WriteLine($"{indexedStudent.Index + 1} | {student.StudentNumber} | {student.User.FirstName} {student.User.LastName} | {student.CurrentGpa!.Value.ToString("F2", culture)}");
}
var q15Rank100 = q15Leaderboard.ElementAtOrDefault(99);
if (q15Rank100.Value is not null)
{
    var student = q15Rank100.Value;
    Console.WriteLine($"100 | {student.StudentNumber} | {student.User.FirstName} {student.User.LastName} | {student.CurrentGpa!.Value.ToString("F2", culture)}");
}
else
{
    Console.WriteLine("Rank 100 | Not available");
}

// Q16 - Vice president
var q16MostGradedCourse = db.EnrollmentList
    .Where(enrollment => enrollment.FinalScore.HasValue)
    .GroupBy(enrollment => enrollment.Section.Course)
    .Select(courseGroup => new { Course = courseGroup.Key, Graded = courseGroup.Count() })
    .MaxBy(row => row.Graded)?.Course;

Console.WriteLine("\n// Q16 | Course Code | Term | Average Score | Change");
if (q16MostGradedCourse is not null)
{
    var q16Averages = db.EnrollmentList
        .Where(enrollment => enrollment.Section.CourseId == q16MostGradedCourse.Id && enrollment.FinalScore.HasValue)
        .GroupBy(enrollment => enrollment.Section.Term)
        .Select(termGroup => new
        {
            Term = termGroup.Key,
            AverageScore = termGroup.Average(enrollment => enrollment.FinalScore!.Value)
        })
        .OrderBy(row => row.Term.Id)
        .ToArray()
        .TakeLast(5)
        .ToArray();

    var q16Changes = q16Averages.Zip(
        q16Averages.Skip(1),
        (previousTerm, currentTerm) => new
        {
            currentTerm.Term,
            currentTerm.AverageScore,
            Change = currentTerm.AverageScore - previousTerm.AverageScore
        });

    foreach (var row in q16Changes)
    {
        var changeText = row.Change >= 0 ? $"+{row.Change.ToString("F2", culture)}" : row.Change.ToString("F2", culture);
        Console.WriteLine($"{q16MostGradedCourse.Code} | {row.Term.TermCode} | {row.AverageScore.ToString("F2", culture)} | {changeText}");
    }
}

// Q17 - Collections
var q17WalletStudentIds = db.PaymentList
    .Where(payment => payment.PaymentMethod.Code == "WALLET" && payment.Status == 2)
    .Select(payment => payment.Invoice.StudentId)
    .ToHashSet();

var q17 = db.StudentList
    .Where(student => q17WalletStudentIds.Contains(student.Id))
    .Select(student => new
    {
        Student = student,
        OpenInvoices = student.Invoices.Where(invoice => invoice.TotalAmount > invoice.PaidAmount).ToArray()
    })
    .Where(item => item.OpenInvoices.Length > 0)
    .Select(item => new
    {
        StudentNumber = item.Student.StudentNumber,
        StudentName = $"{item.Student.User.FirstName} {item.Student.User.LastName}",
        OpenInvoices = item.OpenInvoices.Length,
        Remaining = item.OpenInvoices.Sum(invoice => invoice.TotalAmount - invoice.PaidAmount)
    })
    .OrderByDescending(row => row.Remaining)
    .ThenBy(row => row.StudentNumber);

Console.WriteLine("\n// Q17 | Student Number | Student Name | Open Invoices | Remaining (EGP)");
foreach (var row in q17)
    Console.WriteLine($"{row.StudentNumber} | {row.StudentName} | {row.OpenInvoices} | {row.Remaining.ToString("N0", culture)}");

// Q18 - Student success officer
var q18 = db.EnrollmentList
    .OrderByDescending(enrollment => enrollment.EnrolledAtUtc)
    .ThenByDescending(enrollment => enrollment.Id)
    .DistinctBy(enrollment => enrollment.StudentId)
    .Where(enrollment => enrollment.EnrollmentStatus.Code is "DROPPED" or "WITHDRAWN")
    .Select(enrollment => new
    {
        StudentNumber = enrollment.Student.StudentNumber,
        CourseCode = enrollment.Section.Course.Code,
        Status = enrollment.EnrollmentStatus.Name,
        EnrolledOn = DateOnly.FromDateTime(enrollment.EnrolledAtUtc)
    });

Console.WriteLine("\n// Q18 | Student Number | Course Code | Status | Enrolled On");
foreach (var row in q18)
    Console.WriteLine($"{row.StudentNumber} | {row.CourseCode} | {row.Status} | {row.EnrolledOn:yyyy-MM-dd}");

// Q19 - Exam committee
// Filter to multiple-choice answers before grouping because AttemptAnswerList is very large.
var q19 = db.AttemptAnswerList
    .Where(answer => answer.Question.QuestionType == 1)
    .GroupBy(answer => answer.Question)
    .Select(answerGroup => new
    {
        Question = answerGroup.Key,
        Answers = answerGroup.Count(),
        Correct = answerGroup.Count(answer => answer.SelectedChoice is not null && answer.SelectedChoice.IsCorrect)
    })
    .Where(row => row.Answers >= 50)
    .Select(row => new
    {
        row.Question.Id,
        Prompt = row.Question.Prompt.Length > 30 ? row.Question.Prompt[..30] + "…" : row.Question.Prompt,
        row.Answers,
        CorrectPercent = row.Answers == 0 ? 0m : row.Correct * 100m / row.Answers
    })
    .OrderBy(row => row.CorrectPercent)
    .ThenBy(row => row.Id)
    .Take(10);

Console.WriteLine("\n// Q19 | Question Id | Prompt (first 30 chars) | Answers | Correct");
foreach (var row in q19)
    Console.WriteLine($"{row.Id} | {row.Prompt} | {row.Answers} | {row.CorrectPercent.ToString("F1", culture)}%");

// Q20 - Academic advisor
var q20 = db.ProgramMembershipList
    .Where(membership => membership.IsActive
        && !membership.IsDeleted
        && membership.Program.IsActive
        && !membership.Program.IsDeleted)
    .Select(membership => new
    {
        Membership = membership,
        FirstTermCourses = membership.Program.ProgramCourses
            .Where(programCourse => programCourse.IsRequired && programCourse.RecommendedTerm == 1)
            .ToArray()
    })
    .Where(item => item.FirstTermCourses.Length > 0
        && item.FirstTermCourses.All(programCourse => item.Membership.Student.Enrollments.Any(enrollment =>
            enrollment.Section.CourseId == programCourse.CourseId
            && enrollment.EnrollmentStatus.Code == "COMPLETED"
            && enrollment.FinalScore.HasValue
            && enrollment.FinalScore.Value >= programCourse.Course.PassingScore)))
    .Select(item => new
    {
        ProgramCode = item.Membership.Program.Code,
        StudentNumber = item.Membership.Student.StudentNumber,
        StudentName = $"{item.Membership.Student.User.FirstName} {item.Membership.Student.User.LastName}",
        FirstTermCourses = item.FirstTermCourses.Length
    })
    .OrderBy(row => row.ProgramCode)
    .ThenBy(row => row.StudentNumber);

Console.WriteLine("\n// Q20 | Program Code | Student Number | Student Name | First-Term Courses");
foreach (var row in q20)
    Console.WriteLine($"{row.ProgramCode} | {row.StudentNumber} | {row.StudentName} | {row.FirstTermCourses}");
