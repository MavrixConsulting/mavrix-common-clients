# Mavrix.Common.Dataverse

A lightweight helper library for interacting with Microsoft Dataverse using .NET (net8.0 / net9.0 / net10.0).
Provides:
- `IDataverseHttpClient` (Managed Identity auth & retry handling)
- Generic repository `IDataverseRepository<T>` for CRUD, upsert, delete, associations
- `IDataverseBatchService` for atomic multi-operation change sets across tables
- Fluent OData query builder (select, filter, expand, order, apply, top, count)
- Typed read and write request options with support for additional headers
- DTO base + attribute (`DataverseTable` + `DataverseSetNameAttribute`)
- Deserialization model for Dataverse RemoteExecutionContext (Service Bus plugin messages)

## Installation
NuGet package: `Mavrix.Common.Dataverse`
```
dotnet add package Mavrix.Common.Dataverse
```

## Configuration (`appsettings.json`)
```json
{
  "Dataverse": { "BaseUrl": "https://YOURORG.crm4.dynamics.com" }
}
```

`Dataverse:BaseUrl` is required and must be an absolute HTTP or HTTPS URL. Missing or invalid values fail host startup validation.

## Dependency Injection (`Program.cs`)
```
var builder = WebApplication.CreateBuilder(args);

builder.Services.AddDataverseClient(builder.Configuration)
                .AddDataverseRepository<Account>()
                .AddDataverseRepository<Contact>();

builder.Logging.AddDataverseDefaultLoggingSettings();
```

### Multiple Dataverse environments (keyed services)

Register each environment with a string key. The default configuration section is `{serviceKey}:Dataverse`:

```json
{
  "Primary": { "Dataverse": { "BaseUrl": "https://primary.crm4.dynamics.com" } },
  "Secondary": { "Dataverse": { "BaseUrl": "https://secondary.crm4.dynamics.com" } }
}
```

```csharp
builder.Services
    .AddKeyedDataverseClient("Primary")
    .AddKeyedDataverseRepository<Account>("Primary")
    .AddKeyedDataverseClient("Secondary")
    .AddKeyedDataverseRepository<Account>("Secondary");

// Optional: register a pager for each table/key that needs protected continuation tokens.
builder.Services.AddKeyedDataverseContinuationTokens<Account>("Primary");
builder.Services.AddKeyedDataverseContinuationTokens<Account>("Secondary");
```

Use constructor injection to select the environment (requires `Microsoft.Extensions.DependencyInjection`):

```csharp
public class AccountSyncService(
    [FromKeyedServices("Primary")] IDataverseRepository<Account> source,
    [FromKeyedServices("Secondary")] IDataverseRepository<Account> destination,
    [FromKeyedServices("Secondary")] IDataverseBatchService batchService)
{
    public async Task CopyAsync(Guid id, CancellationToken ct)
    {
        var account = await source.GetAsync(id, cancellationToken: ct);
        if (account is not null)
        {
            await destination.UpsertAsync(id, account, cancellationToken: ct);
        }
    }

    public async Task CreateAsync(Account account, CancellationToken ct)
    {
        await batchService.CreateChangeSet().Create(account).ExecuteAsync(ct);
    }
}
```

- Each client registration also registers a keyed singleton batch service. Repositories and pagers are singleton services and always resolve dependencies with the same key; they never fall back to the unkeyed client.
- Existing unkeyed registrations can coexist with keyed registrations and remain unchanged. Keyed registration alone does not provide an unkeyed client, repository, batch service, or serializer.
- `IConfiguration` must be registered in DI, as it is by the standard application builders. Override the section with `AddKeyedDataverseClient("Primary", configurationSectionPath: "Connections:Primary")`. Missing or invalid base URLs fail host startup validation.
- `configureSerializer` customizes serializer options independently for each key. Shared `IDataverseJsonSerializerOptionsConfigurator` registrations still apply after that callback.
- By default, environments share the token provider, which caches tokens per scope. Register a keyed `IAzureTokenProvider` to use different credentials for a particular key. With `useManagedIdentity: false`, supply either a keyed or shared token provider yourself.
- Named HTTP clients use `Dataverse:{serviceKey}`. Customize them with, for example, `builder.Services.AddHttpClient("Dataverse:Primary").ConfigureHttpClient(client => client.Timeout = TimeSpan.FromSeconds(60))`. The existing default logging filters target the unkeyed client; add filters for the named clients separately if needed.
- Client keys must be non-empty and unique; registering a client key twice throws. Re-registering the same repository or pager is safe.
- Keyed continuation-token options are shared by all tables using that key. Set their lifetime with `AddKeyedDataverseContinuationTokens<Account>("Primary", options => options.Lifetime = TimeSpan.FromMinutes(10))`. Tokens cannot be reused under another key, even if both keys target the same environment. Configure a shared Data Protection key ring and application name when running multiple application instances.

## Define Table DTOs
```csharp
[DataverseSetName("accounts")]
public class Account : DataverseTable
{
    [JsonPropertyName("accountid")] public override Guid? Id { get; set; }
    [JsonPropertyName("name")] public string? Name { get; set; }
}
```

## Lookup Attributes in DTOs
Use `Lookup<T>` for Dataverse single-valued navigation properties that need `@odata.bind` payloads.

Define lookup columns on your DTO:
```csharp
[DataverseSetName("contacts")]
public class Contact : DataverseTable
{
    [JsonPropertyName("contactid")]
    public override Guid? Id { get; set; }

    [JsonPropertyName("ParentCustomerId_account@odata.bind")]
    public Lookup<Account>? ParentCustomerIdAccount { get; set; }

    [JsonPropertyName("ParentCustomerId_contact@odata.bind")]
    public Lookup<Contact>? ParentCustomerIdContact { get; set; }

    [JsonPropertyName("AccountId@odata.bind")]
    public Lookup<Account>? AccountId { get; set; }
}
```

Assign lookup values:
```csharp
// By GUID (implicit conversion from Guid)
contact.AccountId = accountId;

// By nullable GUID (null => no value written because nulls are ignored)
contact.ParentCustomerIdContact = maybeParentContactId;

// By alternate key: /accounts(accountnumber='ACME-001')
contact.AccountId = new Lookup<Account>("accountnumber", "ACME-001");

// By raw key expression when needed
contact.AccountId = new Lookup<Account>("accountnumber='ACME-001'");
```

Notes:
- `T` in `Lookup<T>` must be a Dataverse table type with `[DataverseSetName("...")]`.
- String key values are escaped automatically for single quotes.
- Serialized output is written as the correct bind path (for example `/accounts(<key>)`).

## DataverseKey
Use `DataverseKey` when you need to address records by GUID, alternate keys, composite alternate keys, or a raw key expression.

Create keys:
```csharp
var byGuid = new DataverseKey(accountId);

// Single alternate key: accountnumber='ACME-001'
var byAltKey = new DataverseKey("accountnumber", "ACME-001");

// Composite alternate key: customercode='ACME',region='EU'
var byComposite = new DataverseKey(("customercode", "ACME"), ("region", "EU"));

// Raw key expression when needed
var byRaw = new DataverseKey("accountnumber='ACME-001'");
```

Use keys with repository overloads:
```csharp
var qb = new DataverseQueryBuilder().Select("accountid", "name");

var account = await _accounts.GetAsync(byAltKey, qb, ct);
await _accounts.UpdateAsync(byAltKey, partialEntity, ct);
await _accounts.UpsertAsync(byAltKey, fullEntity, ct);
await _accounts.DeleteAsync(byAltKey, ct);
```

Use keys with lookup values:
```csharp
var parentKey = new DataverseKey("accountnumber", "ACME-001");
contact.AccountId = parentKey; // implicit DataverseKey -> Lookup<Account>
```

When to use `Guid` vs `DataverseKey`:
- Use `Guid` overloads when you already have the Dataverse record ID.
- Use `DataverseKey` overloads when you need alternate key support, composite key support, or want to pass a raw OData key expression.
- `DataverseKey` also keeps key construction consistent between repository methods and `Lookup<T>` assignments.

## Basic CRUD
```csharp
public class AccountService
{
    private readonly IDataverseRepository<Account> _accounts;
    public AccountService(IDataverseRepository<Account> accounts) => _accounts = accounts;

    public Task<Guid?> CreateAsync(string name, CancellationToken ct) =>
        _accounts.CreateAsync(new Account { Name = name }, cancellationToken: ct).AsTask();

    public Task<Account?> GetAsync(Guid id, CancellationToken ct)
    {
        var qb = new DataverseQueryBuilder().Select("accountid","name");
        return _accounts.GetAsync(id, qb, cancellationToken: ct).AsTask();
    }
}
```

`GetAsync` returns `null` when the record does not exist (Dataverse error `0x80040217`). Other errors, including other 404 responses such as an invalid entity set name, still throw `DataverseException`.

## Query Builder Examples
Select + filter + top:
```csharp
var qb = new DataverseQueryBuilder()
    .Select("accountid","name")
    .Filter(new FilterBuilder("statecode eq 0").And("name eq 'Test'"))
    .Top(10);
await foreach (var acc in _accounts.GetListAsync(qb, cancellationToken: ct)) { }
```
Expand + nested select + read request options:
```csharp
var qb = new DataverseQueryBuilder()
    .Select("accountid","name")
    .AddExpand(new ExpandBuilder("primarycontactid").WithSelect("fullname","emailaddress1"));
var account = await _accounts.GetAsync(
    id,
    qb,
    new DataverseReadOptions { IncludeAnnotations = "*" },
    cancellationToken: ct);
```
Order + count:
```csharp
var qb = new DataverseQueryBuilder()
    .Select("accountid")
    .OrderBy("name asc")
    .Count();
```

## Paging One Page at a Time
`GetListAsync` follows every `@odata.nextLink` until all records are read. When a caller must control paging itself (for example an API that returns one page per request), use `GetPageAsync` and `GetNextPageAsync`:
```csharp
var readOptions = new DataverseReadOptions { MaxPageSize = 500 };

var page = await _accounts.GetPageAsync(qb, readOptions, ct);
while (page.HasMore)
{
    page = await _accounts.GetNextPageAsync(page.NextLink!, readOptions, ct);
}
```
Pass the same read options for every page. `GetNextPageAsync` only follows links to the repository's entity set in the configured Dataverse environment and throws `ArgumentException` otherwise; use `IsNextLinkFor` to validate a link without throwing.

`NextLink` is the raw Dataverse link and contains the entity set, query and paging cookie. Do not return it unprotected to external consumers; use the protected pager below instead.

### Protected continuation tokens for external consumers
`IDataversePager<T>` picks the first or next page and turns the next link into an encrypted, tamper-proof, time-limited token that is safe to return from an API:
```csharp
builder.Services.AddDataverseRepository<Account>();
builder.Services.AddDataverseContinuationTokens(o => o.Lifetime = TimeSpan.FromMinutes(5));

public class AccountService(IDataversePager<Account> pager)
{
    public async Task<AccountPage?> GetPageAsync(string? continuationToken, CancellationToken ct)
    {
        var query = new DataverseQueryBuilder().Select("accountid", "name").Filter("statecode eq 0");
        var page = await pager.GetPageAsync(query, continuationToken, new DataverseReadOptions { MaxPageSize = 1000 }, ct);
        if (page is null)
        {
            return null; // invalid, changed, expired or foreign token -> 400 Bad Request
        }

        return new AccountPage([.. page.Items.Select(Map)], page.ContinuationToken);
    }
}
```
- Tokens are protected with the entity set name as Data Protection purpose and the exact first-page query as sub-purpose, so a token from one table, endpoint or filter cannot be replayed against another. Build the same query for every page (avoid values such as the current time in the filter).
- The token lifetime is checked on every request; tokens can still be reused until they expire.
- Tokens are protected with ASP.NET Core Data Protection's time-limited protector; `AddDataverseContinuationTokens` calls `services.AddDataProtection()` for you. When running on multiple instances, configure a shared key ring and application name in the host (for example `services.AddDataProtection().SetApplicationName(...).PersistKeysTo...`).
- A valid token is not authorization: still authorize every request.

## Associations / References
```csharp
await _accounts.AssociateLinkEntityAsync(
    accountId,
    relationshipName: "contact_customer_accounts", // Relationship logical name
    targetSetName: "contacts",
    targetKey: contactId,
    cancellationToken: ct);

await _accounts.DisassociateLinkEntityAsync(accountId, "contact_customer_accounts", contactId, ct);

// Remove single-valued lookup
await _accounts.RemoveReferenceValueAsync(accountId, "primarycontactid", ct);
```

The disassociation example sends `DELETE accounts({accountId})/contact_customer_accounts({contactId})/$ref`.

## File Columns
File column contents are not returned with the record; selecting the column only yields the file id. Use `DownloadFileAsync` to download the contents together with the file name, MIME type and size (`GET accounts({id})/sample_filecolumn/$value`):
```csharp
await using var file = await _accounts.DownloadFileAsync(accountId, "sample_filecolumn", ct);
if (file is not null)
{
    // file.FileName, file.MimeType, file.FileSize
    await file.Content.CopyToAsync(destination, ct);   // stream it
    // or: byte[] bytes = await file.ReadAllBytesAsync(ct);
}
```
Returns `null` when the record or file does not exist. The content is streamed from the response, so dispose the result.

## Update vs Upsert
```csharp
await _accounts.UpdateAsync(id, partialEntity, ct); // PATCH (If-Match: *)
await _accounts.UpsertAsync(id, fullEntity, ct);    // PUT
```

## Atomic Change Sets (Batch)
Use `IDataverseBatchService` when you need operations across multiple tables to succeed or fail as one transaction.

```csharp
public class ContactWriteService
{
    private readonly IDataverseBatchService _batchService;

    public ContactWriteService(IDataverseBatchService batchService)
    {
        _batchService = batchService;
    }

    public async Task UpdateContactAndCreateRelatedAsync(Guid contactId, CancellationToken ct)
    {
        var result = await _batchService
            .CreateChangeSet()
            .Update(
                new DataverseKey("emailaddress1", "ada@example.com"),
                new Contact
                {
                    ParentCustomerIdContact = Guid.NewGuid()
                },
                contentId: 1)
            .Create(
                new Account(),
                contentId: 2)
            .ExecuteAsync(ct);

        var updatedContactId = result.GetCreatedEntityId(1);
        var createdTaskId = result.GetCreatedEntityId(2);
    }
}
```

Notes:
- `GET` is not allowed inside a change set.
- Operations are executed in order and rolled back if one fails.
- Use `contentId` + `$n` references when one operation depends on a created record URI.
- Alternate keys are supported through `DataverseKey` in typed overloads, for example `new DataverseKey("emailaddress1", "ada@example.com")`.
- Headers on the outer `$batch` request are not applied to the operations inside it, so HTTP handlers cannot add per-operation headers. Pass write options per operation, or set change-set defaults (below).

### Change set default write options
Pass `DataverseWriteOptions` to apply options to every operation in the change set, for example to bypass synchronous custom logic during migrations. Options passed to an individual operation override matching defaults.

```csharp
var bypassOptions = new DataverseWriteOptions
{
    BypassBusinessLogic = DataverseBypassLogic.CustomSync
};

var result = await _batchService
    .CreateChangeSet(bypassOptions)
    .Update(new DataverseKey("emailaddress1", "ada@example.com"), new Contact(), contentId: 1)
    .Create(new Account(), contentId: 2)
    .ExecuteAsync(ct);
```

The caller needs the `prvBypassCustomBusinessLogic` privilege. When mocking `IDataverseBatchService`, forward the argument so each recorder receives the same defaults:
```csharp
var recordedChangeSets = new List<RecordingDataverseChangeSet>();
batchService.CreateChangeSet(Arg.Any<DataverseWriteOptions?>())
    .Returns(ci =>
    {
        var recorded = new RecordingDataverseChangeSet(jsonOptions, ci.Arg<DataverseWriteOptions?>());
        recordedChangeSets.Add(recorded);
        return recorded;
    });
```

### Batch testability seam
`IDataverseBatchService.CreateChangeSet()` returns `IDataverseChangeSet`, so both the service and its fluent change sets can be substituted with NSubstitute.
This is a breaking change in 2.0.0: implementations of the service interface must return `IDataverseChangeSet`.
The concrete `DataverseBatchService.CreateChangeSet()` still returns `DataverseBatchBuilder`.

For typed assertions without configuring fluent substitutes or HTTP clients, install the companion package **in the test project only**:

```shell
dotnet add package Mavrix.Common.Dataverse.Testing --version 2.0.0
```

It targets the same frameworks as the main package and adds no test-framework, NSubstitute or Service Bus dependencies.

The following service still receives `IDataverseBatchService` through constructor injection and calls `CreateChangeSet()` directly:

```csharp
public sealed class ContactWriteService(IDataverseBatchService batchService)
{
    public async Task UpdateContactAndCreateRelatedAsync(Guid contactId, CancellationToken ct)
    {
        await batchService.CreateChangeSet()
            .Update(new DataverseKey(contactId), new Contact(), contentId: 1)
            .Create(new Account(), contentId: 2)
            .ExecuteAsync(ct);
    }
}
```

Test using xUnit and NSubstitute:

```csharp
using Mavrix.Common.Dataverse.Testing;
using Mavrix.Common.Dataverse.Serialization;

[Fact]
public async Task Handler_Builds_Expected_Batch_Operations_With_Mocked_BatchService()
{
    var jsonOptions = DataverseJsonSerializerOptionsFactory.Create(null, []);
    var recorded = new RecordingDataverseChangeSet(jsonOptions);
    var batchService = Substitute.For<IDataverseBatchService>();
    batchService.CreateChangeSet().Returns(recorded);
    var sut = new ContactWriteService(batchService);
    var contactId = Guid.NewGuid();

    await sut.UpdateContactAndCreateRelatedAsync(contactId, CancellationToken.None);

    Assert.Single(recorded.Updates<Contact>());
    Assert.Single(recorded.Creates<Account>());
    Assert.Equal(new DataverseKey(contactId), recorded.RecordedOperations[0].Key);
    Assert.Equal(1, recorded.ExecutionCount);
}
```

`Creates<T>()`, `Updates<T>()` and `Upserts<T>()` expose original payloads for the exact generic table type.
`RecordedOperations` also exposes insertion order, method, table type, keys, content IDs and the original per-operation options (before merging with defaults), including deletes.
Payloads and options retain object references, not deep snapshots; avoid mutating them after adding operations.
Create a fresh recorder for each change set when the code under test builds multiple batches.

`Operations` exposes the real builder's serialized operations and merged headers, for focused assertions about omitted properties, explicit nulls or OData bindings.
Pass the application's actual serializer configuration (including custom configurators), not unrelated test defaults.
The public `DataverseBatchBuilder` constructor also allows composing a real builder with a substituted `IDataverseBatchService` executor.

Execution records attempts and the last cancellation token, rejects empty change sets, and honors pre-canceled tokens.
Set `Result` to supply operation results/created IDs, or `ExecuteHandler` to simulate asynchronous outcomes and failures:

```csharp
recorded.ExecuteHandler = ct => ValueTask.FromException<DataverseBatchResult>(
    new InvalidOperationException("Simulated execution failure"));
```

The default result is empty; it does not invent successful operation responses or generated IDs.
The recorder does not send HTTP, enforce Dataverse server rules or simulate rollback.

If you build operations directly (without the fluent builder), pass the shared `JsonSerializerOptions` explicitly:
```csharp
var jsonOptions = serviceProvider.GetRequiredService<JsonSerializerOptions>();

var updateOperation = DataverseBatchOperation.Update(
    new DataverseKey("emailaddress1", "ada@example.com"),
    new Contact { ParentCustomerIdContact = Guid.NewGuid() },
    jsonOptions,
    contentId: 1);

var createOperation = DataverseBatchOperation.Create(
    new Account(),
    jsonOptions,
    contentId: 2);
```

## RemoteExecutionContext Deserialization
```csharp
var context = JsonSerializer.Deserialize<DataverseExecutionContext>(jsonBody, new JsonSerializerOptions
{
    PropertyNameCaseInsensitive = true
});

var target = context?.Target;       // Entity
var pre = context?.PreImage;        // Pre image
var post = context?.PostImage;      // Post image
if (target?.TryGetAttributeValue<string>("name", out var name)) { }
```
Supports: InputParameters, Pre/Post images, nested ParentContext, OptionSetValue, EntityReference, Money, EntityCollection, ColumnSet, Relationship, primitives, Microsoft `/Date(�. )/` timestamps.

### Building contexts for tests

The companion `Mavrix.Common.Dataverse.Testing` package includes `DataverseContextBuilder`:

```csharp
using Mavrix.Common.Dataverse.Context;
using Mavrix.Common.Dataverse.Testing;

var context = DataverseContextBuilder.Update("mavx_exit", exitId)
    .WithTargetAttribute("statuscode", new OptionSetValue { Value = 2 })
    .WithTargetAttribute("mavx_contact_id", new EntityReference
    {
        LogicalName = "contact",
        Id = contactId
    })
    .WithTargetAttribute("mavx_section_id", null)
    .WithPreImageAttribute("statuscode", new OptionSetValue { Value = 1 })
    .WithStage(40)
    .WithOperationCreatedOn(new DateTimeOffset(2026, 11, 1, 0, 0, 0, TimeSpan.Zero))
    .Build();

await handler.HandleAsync(context, cancellationToken);
```

- `Create`, `Update` and `Delete` require explicit entity names and IDs. The default stage is 40; timestamps are absent unless supplied.
- Create/Update use an `Entity` target. Delete uses an `EntityReference` input parameter, so the existing `context.Target` convenience property is null for Delete.
- Use `new DataverseContextBuilder(messageName, entityName, id)` for other messages; no target is inferred.
- `WithInputParameter` supports additional parameters or an explicit replacement Target.
- Pre/post images are absent unless supplied; they are not inferred from the target. Use `WithPreImage`/`WithPostImage` for full entities or the attribute helpers for sparse images. Both accept custom image names.
- Explicit null attributes remain present; unspecified attributes remain absent.
- Request, organization and user IDs, and parent context can be set explicitly.
- Each `Build()` creates independent context, target and image collections. Attribute values, arbitrary input values and parent contexts are shallow references, not deep clones.

#### Service Bus trigger tests

Functions that parse the message body themselves need JSON, not a context object. `BuildJson()` writes the Dataverse (DataContract JSON) message format, so the function's own `ToObjectFromJson<DataverseExecutionContext>()` call is exercised. The package has no Service Bus dependency; create the message in your test project:

```csharp
var json = DataverseContextBuilder.Update("mavx_occupation", occupationId)
    .WithTargetAttribute("mavx_start_date", new DateTime(2026, 11, 1, 0, 0, 0, DateTimeKind.Utc))
    .BuildJson();

var message = ServiceBusModelFactory.ServiceBusReceivedMessage(body: BinaryData.FromString(json));
await function.Run(message, actions, CancellationToken.None);
```

- Supported values: `null`, `string`, `bool`, `int`, `long`, `decimal`, finite `double`, `Guid`, UTC `DateTime`, `DateTimeOffset`, `OptionSetValue`, `EntityReference`, `Money` and `EntityCollection` (plus `Entity` as an input parameter). Anything else, including `DateOnly`, local/unspecified `DateTime` and `Relationship`/`ColumnSet`, throws `NotSupportedException` instead of producing a guessed format.
- Dates are written as `/Date(milliseconds+0000)/`. The parser reads them back as `DateTimeOffset`, exactly as it does for real Dataverse messages.
- Target and input-parameter entities carry an `Entity` `__type` discriminator; image entities do not, matching the SDK's DataContract output.
- Only modeled context properties are written. This is not a complete Dataverse serializer: keep at least one sanitized, real captured message per entity/message as a fixture to guard against format drift.

The production context converters remain read-only; JSON writing lives only in the testing package.

## Authentication
Uses `DefaultAzureCredential` (Managed Identity, Service Principal, etc.). Ensure:
1. Managed Identity / App Registration has Dataverse Application User.
2. Proper security role assigned.

To supply your own token provider instead of registering `ManagedIdentityTokenProvider`, call `AddDataverseClient` with `useManagedIdentity: false`:
```csharp
builder.Services.AddDataverseClient(builder.Configuration, useManagedIdentity: false);
```

## Resilience & Logging
- Automatic retry (HTTP 429) with exponential backoff (max 3).
- `AddDataverseDefaultLoggingSettings()` suppresses noisy `HttpClient` traces (keeps warnings+).

## Request Options
Read and write methods accept typed Dataverse options and an escape hatch for additional headers. For example, read options can request annotations and page size; write options can bypass custom business logic:
```csharp
var readOptions = new DataverseReadOptions { IncludeAnnotations = "*", MaxPageSize = 5000 };
var writeOptions = new DataverseWriteOptions { BypassBusinessLogic = DataverseBypassLogic.CustomSync };
await _accounts.UpdateAsync(id, account, writeOptions, cancellationToken: ct);
```
Use `AdditionalHeaders` for headers not represented by typed properties. The client protects protocol headers that it controls.

## Error Handling
Throws:
- `DataverseHttpClient.DataverseException` (Dataverse logical error; contains StatusCode, Code, Message)
- `DataverseHttpClient.DataverseHttpClientException` (unexpected HTTP failure)

## JSON Serialization Customization
Default behavior:
- Ignores null values (`JsonIgnoreCondition.WhenWritingNull`)
- Skips serializing collections when they are null or empty
- Leaves strings untouched (empty strings are written)

You can customize the shared `JsonSerializerOptions` in two (combinable) ways:

1. Inline configuration lambda (per application – passed to `AddDataverseClient`):
```csharp
builder.Services.AddDataverseClient(builder.Configuration, opts =>
{
    opts.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    opts.WriteIndented = true;          // example
    opts.Converters.Add(new JsonStringEnumConverter());
});
```

2. One or more configurator classes implementing `IDataverseJsonSerializerOptionsConfigurator`:
```
public sealed class MyDataverseSerializerConfigurator : IDataverseJsonSerializerOptionsConfigurator
{
    public void Configure(JsonSerializerOptions options)
    {
        options.Converters.Add(new JsonStringEnumConverter());
    }
}

builder.Services.AddDataverseJsonSerializerConfigurator(new MyDataverseSerializerConfigurator());

builder.Services.AddDataverseClient(builder.Configuration); // builds options after configurators are registered
```

3. Combine both (lambda runs first, then each configurator in registration order):
```csharp
builder.Services
    .AddDataverseJsonSerializerConfigurator(new MyDataverseSerializerConfigurator())
    .AddDataverseJsonSerializerConfigurator(new AnotherConfigurator())
    .AddDataverseClient(builder.Configuration, opts =>
    {
        // Base tweaks; later configurators can override
        opts.WriteIndented = true;
    });
```

If you never call `AddDataverseJsonSerializerConfigurator` you still get sensible defaults (and optional lambda changes). If you only want configurators, omit the lambda. For more granular control over ordering, place logic in configurators instead of the lambda.

## Versioning
Current: `2.0.0`. Breaking changes => major increment.

## License
MIT (see `LICENSE`).

## Notes
Extend DTOs with additional logical column names as required.