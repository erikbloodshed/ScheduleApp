# Tests

TUnit and AwesomeAssertions, over a real PostgreSQL; nothing is mocked but what only a window has. What's tested where is ADR
0014.

- **Names are sentences**: `A_line_someone_typed_over_is_left_alone`.
- **A database test's class** inherits its project's test base, and carries `[NotInParallel(DatabaseCollection.Name)]` and
  `[ClassDataSource<DatabaseFixture>(Shared = SharedType.Keyed, Key = DatabaseCollection.Name)]`. Without the first its tests
  share a database at the same time; without the second it can't be constructed. Respawn empties the database before each test.
- **Everything else runs in parallel**, a class's own tests too, each with a new instance of its class.
- **A screen state's test** derives `ScreenTestBase`: `ShopAsync()` gives it two employees, two scheduled days and some
  punches, and its clock stands at 17 June 2026, 5 PM. It runs in `UiThread.RunAsync` and waits with `Settle.UntilAsync`, never a
  fixed delay.
- **Decimal test data** goes in a `[MethodDataSource]` method, as an attribute can't hold a `decimal`.
- **A component's test** builds its context with `AppServices.NewContext()`, and awaits bUnit's waits.
- **Workbook tests need `SYNCFUSION_LICENSE_KEY`**: without it Syncfusion adds a trial line to each sheet.
