# Assignment coverage checklist

## Part A — LINQ (20/20)

| ID | Request covered | Required operator / condition |
|---|---|---|
| Q01 | Active AI courses with published module count | `Where`, `Any`, `Count`, ordering |
| Q02 | CS instructors in 2026-SPRING, sections and distinct courses | `SelectMany` with result selectors, `GroupBy`, `Distinct` |
| Q03 | Average graded score by term + department, at least 50 | Composite-key `GroupBy`, ignore null `FinalScore` |
| Q04 | Student debt and invoice count over EGP 15,000 | .NET 9 `AggregateBy` with tuple seed; no `GroupBy` |
| Q05 | Billing totals for every term including empty terms | .NET 10 `LeftJoin` |
| Q06 | Failed course followed by a later pass of the same course | Later term and course passing-score check |
| Q07 | Outstanding required courses for S202000001 | `ExceptBy` |
| Q08 | Contacts for busiest 2026-SPRING section, unique by e-mail | `UnionBy` |
| Q09 | CS students missing a prerequisite pass | `ToLookup` with `(student, course)` tuple key |
| Q10 | Sections above capacity | `ToDictionary`; count only capacity-counting statuses |
| Q11 | CS 2025-SPRING letter-grade distribution | .NET 9 `CountBy` |
| Q12 | First five required courses in each active program | `Aggregate`; no `string.Join` |
| Q13 | Busiest and quietest CS sections per course | `MaxBy`, `MinBy` |
| Q14 | CS101 exam seating, groups of 40 | `Chunk`; last name then first name |
| Q15 | GPA leaderboard page 3 plus rank 100 | .NET 9 `Index()`, `Skip`, `Take`, `ElementAtOrDefault` |
| Q16 | Last four graded terms of most-graded course and term-over-term change | `TakeLast`, `Zip` |
| Q17 | Wallet payers with open invoices | `ToHashSet`, `Contains` |
| Q18 | Latest dropped/withdrawn enrollment per student | Sort first, then `DistinctBy` |
| Q19 | Ten hardest MCQ questions, filter before grouping | Filter first; at least 50 answers; percent correct |
| Q20 | Students passing all required first-term courses | `All` with nested `Any`; course `PassingScore` |

## Part B — Dapper (10/10)

| ID | Request covered | Required Dapper / SQL technique |
|---|---|---|
| D01 | Optional course filters and two pages | `DynamicParameters`, parameterized `OFFSET/FETCH`, `QueryAsync` |
| D02 | Existing and ghost e-mail login | `QuerySingleOrDefaultAsync`; uniqueness explanation |
| D03 | Idempotent CS999 create/update/verify, twice | `QueryFirstOrDefaultAsync`, `ExecuteScalarAsync` + `OUTPUT INSERTED.Id`, `ExecuteAsync`, `QuerySingleAsync` |
| D04 | Dean dashboard in one round trip | Current-term CTE, three scalar subqueries, `QuerySingleAsync` |
| D05 | Original N+1 timing and optimized result | `Stopwatch`, one joined/grouped query, same output comparison |
| D06 | Section rows with Course object populated | `QueryAsync<Section, Course, Section>` with deliberate default `Id` split; no `splitOn` |
| D07 | Ten largest unpaid invoices with student + user | Two joins, `QueryAsync<Invoice, StudentProfile, User, Invoice>`, explicit `splitOn` |
| D08 | Safe cashier payment with rollback | Transaction on every in-transaction command, overpayment rollback, zero validation, paid status |
| D09 | CS101 term stats | `GROUP BY`, `SUM(CASE...)`, status-code joins, `HAVING`, `QueryAsync` |
| D10 | Retire three course codes idempotently | One `ExecuteAsync`, `WHERE Code IN @Codes`, repeat twice |

## Part C — Bulk Job (B01)

- Reads the `Students` worksheet with ClosedXML.
- Trims student numbers; rejects unknown students and invalid GPAs; prints rejected Excel row numbers.
- Reads the known student numbers and existing GPA values once, using a `HashSet` for membership checks (no oversized `IN` clause).
- Keeps existing GPA for blank GPA cells; writes `NULL` for blank phone cells.
- Last valid duplicate row wins.
- Uses one transactional RepoDb `BulkUpdateAsync`, qualified by `Field.From("StudentNumber")`.
- Reads `AnswerKey` and compares the five report values.
