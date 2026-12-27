# Changelog

## 1.4.8 Stable

- Synchronized the displayed mod version and assembly metadata to 1.4.8 Stable.
- Registered services under their concrete types and cleared service registrations during shutdown, including partial initialization and reinitialization paths.
- Kept failed TM:PE connection removals associated with the originating city so they are not retried against another city's coincidentally reused lane IDs; removal failures are reported rather than treated as success.
- Classified garbage vehicles as Service vehicles instead of Emergency vehicles.
- Normalized legacy snapshot segment and lane ordering before binary-search lookups while preserving the existing save format and treating legacy unknown lane IDs as unknown.
- Added regression coverage for service lifecycle and data flow, TM:PE cleanup failure handling, vehicle classification, snapshot compatibility, and version metadata.
- Made the Cities: Skylines managed-assembly directory configurable through the `CitiesManagedDir` MSBuild property for source builds.

## Validation notes

Automated build and test results are reported with the prepared release materials. Validation does not replace in-game testing with Cities: Skylines 1 and the installed TM:PE version.
