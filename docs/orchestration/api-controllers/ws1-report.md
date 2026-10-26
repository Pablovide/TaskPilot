# WS1 report: identity + admin controllers

## Summary

All 14 operations of `identity.yaml` (5) and `admin.yaml` (9) are exposed as controller actions that return `NotImplementedYet()`.
`dotnet build TaskPilot.slnx -c Release` gives 0 warnings and 0 errors; `dotnet test` stays at 854 passed.

## Files

- `Controllers/Identity/AuthController.cs`, `Controllers/Identity/MeController.cs`
- `Controllers/Admin/UsersController.cs`, `Controllers/Admin/AiProviderController.cs`
- `Contracts/Identity/`: `LoginRequest`, `ChangePasswordRequest`, `MeDto`, `AuthSession`
- `Contracts/Admin/`: `UserDto`, `UserPage`, `CreateUserRequest`, `ChangeRoleRequest`, `AiProvider`, `ConfigureAiProviderRequest`, `AiProviderTestResult`

All paths are under `src/TaskPilot.Api`. `Role` and `ProviderKind` are the Domain enums.

## Operations (14)

| operationId | method | path | controller.action |
|---|---|---|---|
| Login | POST | /auth/login | AuthController.Login |
| RefreshSession | POST | /auth/refresh | AuthController.RefreshSession |
| Logout | POST | /auth/logout | AuthController.Logout |
| GetMe | GET | /me | MeController.GetMe |
| ChangeMyPassword | PUT | /me/password | MeController.ChangeMyPassword |
| CreateUser | POST | /admin/users | UsersController.CreateUser |
| ListUsers | GET | /admin/users | UsersController.ListUsers |
| GetUser | GET | /admin/users/{userId} | UsersController.GetUser |
| ChangeUserRole | PUT | /admin/users/{userId}/role | UsersController.ChangeUserRole |
| DeactivateUser | POST | /admin/users/{userId}/deactivation | UsersController.DeactivateUser |
| ReactivateUser | POST | /admin/users/{userId}/reactivation | UsersController.ReactivateUser |
| GetAiProvider | GET | /admin/ai-provider | AiProviderController.GetAiProvider |
| ConfigureAiProvider | PUT | /admin/ai-provider | AiProviderController.ConfigureAiProvider |
| TestAiProvider | POST | /admin/ai-provider/test | AiProviderController.TestAiProvider |

## Deviations from the contract and why

- `Me` is `MeDto`: `Me` triggers CA1716 (reserved VB keyword), an error under `TreatWarningsAsErrors`. `User` is `UserDto` (Domain clash).
- `UserPage` is a dedicated record (`Items`, `NextCursor`) instead of `CursorPage<UserDto>`, to keep the contract schema name and `$ref` shape.
- `[Produces("application/json")]` is applied per controller class (no `[Route]`), not per action.
- `email` and `endpoint` use `[StringLength]` only; `format: email` / `format: uri` are not modelled (rules allow only StringLength/Range/RegularExpression). `endpoint` is `string?`, not `Uri`.
- `tokenType` (`const: Bearer`) is a plain `string`; `X-Requested-With` `const: TaskPilot` is not enforced (no logic allowed).
- Response headers (`Set-Cookie`, `Location`) are listed in the action `<remarks>` only.
- 429 is declared on every action per the contract, 501 on every action per the rules.

## Requests for the lead

- Confirm the `Me` -> `MeDto` rename, or allow a `CA1716` suppression if the contract name must be kept.
- Consider adding `[Produces]`/problem handling for the `Set-Cookie` and `Location` headers in a shared OpenAPI transformer (headers cannot be expressed declaratively).
