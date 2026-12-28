/*
  Run this against LmsTrainingLab before running LmsDapper.
  It verifies the table names assumed by the submitted Dapper program.
*/
SELECT
    sc.name AS SchemaName,
    tb.name AS TableName
FROM sys.tables AS tb
INNER JOIN sys.schemas AS sc ON sc.schema_id = tb.schema_id
WHERE (sc.name = 'academic' AND tb.name IN ('Courses', 'Departments'))
   OR (sc.name = 'delivery' AND tb.name IN ('Sections', 'Enrollments', 'AcademicTerms'))
   OR (sc.name = 'finance' AND tb.name IN ('Invoices', 'Payments'))
   OR (sc.name = 'identity' AND tb.name IN ('Users', 'StudentProfiles'))
   OR (sc.name = 'ref' AND tb.name IN ('EnrollmentStatuses', 'PaymentMethods'))
ORDER BY sc.name, tb.name;

/* Verify the columns used in the Dapper SQL. */
SELECT
    sc.name AS SchemaName,
    tb.name AS TableName,
    col.name AS ColumnName,
    typ.name AS DataType
FROM sys.columns AS col
INNER JOIN sys.tables AS tb ON tb.object_id = col.object_id
INNER JOIN sys.schemas AS sc ON sc.schema_id = tb.schema_id
INNER JOIN sys.types AS typ ON typ.user_type_id = col.user_type_id
WHERE (sc.name = 'academic' AND tb.name IN ('Courses', 'Departments'))
   OR (sc.name = 'delivery' AND tb.name IN ('Sections', 'Enrollments', 'AcademicTerms'))
   OR (sc.name = 'finance' AND tb.name IN ('Invoices', 'Payments'))
   OR (sc.name = 'identity' AND tb.name IN ('Users', 'StudentProfiles'))
   OR (sc.name = 'ref' AND tb.name IN ('EnrollmentStatuses', 'PaymentMethods'))
ORDER BY sc.name, tb.name, col.column_id;
