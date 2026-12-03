# Changelog

All notable changes to this project will be documented in this file.

The format is based on Keep a Changelog (https://keepachangelog.com/en/1.1.0/) and this project adheres to Semantic Versioning.

## [2.0.0]
### Breaking changes
- **Target framework:** `Mavrix.Common.Dataverse` and `Mavrix.Common.Dataverse.Testing` target .NET 10 (`net10.0`) only. .NET 8 and .NET 9 are no longer supported; retarget consuming applications and test projects before upgrading.
- **Repository and HTTP client signatures:** `GetAsync` and `GetListAsync` now take optional `DataverseReadOptions` before the cancellation token. `CreateAsync`, `UpdateAsync`, `UpsertAsync`, and `DeleteAsync` take optional `DataverseWriteOptions` in the same position, as do the repository's `AssociateLinkEntityAsync`, `DisassociateLinkEntityAsync`, and `RemoveReferenceValueAsync` methods. Pass existing positional tokens as `cancellationToken: ct` and update custom implementations and mock setups for the new signatures.
- **Annotations:** `DataverseQueryBuilder.SetIncludeAnnotations()` and `IncludeAnnotations`, and the HTTP client's `includeAnnotations` boolean parameter, were removed. Pass `new DataverseReadOptions { IncludeAnnotations = "*" }` to the read call to keep requesting all annotations.
- **Interface implementations:** Custom `IDataverseHttpClient` and `IDataverseRepository<T>` implementations must now implement `GetPageAsync`, `GetNextPageAsync`, and `DownloadFileAsync`. Repositories must also implement `IsNextLinkFor` and both the `Guid` and `DataverseKey` download overloads.
- **Batch change-set creation:** `IDataverseBatchService.CreateChangeSet` now takes an optional `DataverseWriteOptions? defaultOptions` parameter and returns `IDataverseChangeSet` instead of `DataverseBatchBuilder`. Update interface implementations and mocks to accept the new argument, and use the interface or `var` at call sites. The concrete `DataverseBatchService` still returns `DataverseBatchBuilder` but also takes the new parameter.
- **Batch operation headers:** `Create`, `Update`, `Upsert`, and `Delete` on `IDataverseChangeSet`, `DataverseBatchBuilder`, and the `DataverseBatchOperation` factories now take `DataverseWriteOptions` instead of a `headers` dictionary. Use typed options or `new DataverseWriteOptions { AdditionalHeaders = headers }` for custom headers. Request options reject reserved headers (including `If-Match`, `If-None-Match`, and `Content-*`); batch updates still set `If-Match: *` automatically.
- **Missing records:** `GetAsync` on the built-in HTTP client and repository now returns `null` for reference types (or `default` for value types on the HTTP client) when Dataverse responds with HTTP 404 and error code `0x80040217`. Check the result instead of catching `DataverseException` for that case. Other 404 errors still throw.
- **Startup configuration:** `AddDataverseClient` now validates `Dataverse:BaseUrl` at startup. Set it to an absolute HTTP or HTTPS URL; missing or invalid values fail options validation.
- **Repository entity-set names:** A whitespace-only `DataverseSetNameAttribute` value now fails repository construction. Use a valid entity-set name.

### Added
- Keyed Dataverse clients, repositories, and batch services for applications connecting to multiple environments, with named configuration, startup validation, and per-key serializer options.
- Single-page reads and optional protected continuation-token pagers, with per-key lifetimes and token isolation for keyed clients.
- Streaming downloads for Dataverse file columns.
- Companion `Mavrix.Common.Dataverse.Testing` package with an execution context builder (in-memory contexts and Dataverse JSON message bodies via `BuildJson()`) and a typed recording change set, without Service Bus or test-framework dependencies.
- Public `DataverseBatchBuilder` constructor for composition with a custom or substituted batch executor.

### Changed
- Added `Microsoft.AspNetCore.DataProtection.Extensions` 10.0.15 for continuation tokens. Several transitive `Microsoft.Extensions.*` dependencies now resolve to 10.0.15; projects pinning older versions may need to update those pins.
- Build and release workflows now build, test and pack the companion testing package alongside the main package using .NET 10.

### Fixed
- `DisassociateLinkEntityAsync` now generates a valid relationship `$ref` URI with the source record ID in parentheses.

## [1.0.7] - 2026-02-25
### Added
- Introduced atomic Dataverse batch change set support via `IDataverseBatchService`, `DataverseBatchService`, and fluent `DataverseBatchBuilder`.
- Added `DataverseBatchOperation` and parsed batch response models (`DataverseBatchResult`, `DataverseBatchOperationResult`) for ordered per-operation outcomes and created entity ID lookup by `content-id`.
- Added `DataverseKey` as a first-class key type supporting GUID, alternate key, composite alternate key, and raw OData key expression scenarios.

### Changed
- Expanded README documentation for the new batch feature, including fluent change set usage and direct operation patterns.
- Expanded README guidance for `DataverseKey` usage across repositories, lookups, and batch operations.

## [1.0.6] - 2026-02-23
### Changed
- Expanded README documentation for `Lookup<T>` usage, including DTO property definitions and assignment patterns (GUID, nullable GUID, alternate key, and raw key expression).

## [1.0.1] - 2025-10-03
### Added
- Centralized `JsonSerializerOptions` with shared configuration and customization hooks.
- `DataverseJsonSerializerOptionsFactory` to build default serializer options.
- `IDataverseJsonSerializerOptionsConfigurator` interface for pluggable serializer customization.
- `AddDataverseJsonSerializerConfigurator` extension method.
- README documentation for JSON serialization customization.

### Changed
- `DataverseRepository<T>` now receives `JsonSerializerOptions` via DI instead of constructing internally.

## [1.0.0] - 2025-10-02
### Added
- Initial release with HTTP client, repository pattern, query builder, DTO base, execution context models, retry & logging helpers.
