# Domain rule coverage matrix

Traceability from every rule of the domain brief (specification, defaults D1-D7, approved design in
[domain-model.md](domain-model.md) including *Review cycle 1 rulings*) to the tests that prove it.
Tests live in `src/TaskPilot.Domain.Tests/<Module>/...`; names below are `Class.Method`, with the
folder given once per section. Every cited test was opened and its assertions read.

- **Success** = test proving the rule when it is satisfied. **Failure** = test proving the rule rejects a violation
  (`-` when the rule has no failing input).
- **Status**: `covered` (success and failure both asserted), `partial` (one side missing), `UNCOVERED` (nothing).
  There is no `partial` or `UNCOVERED` row left; rows marked **(new)** were closed by tests added in this pass.
- Convention tests under `Common/Conventions/` use reflection over `TaskPilot.Domain` (and a source scan for layout).

## Common (shared kernel) - `Common/`

| ID | Rule | Success | Failure | Status |
|---|---|---|---|---|
| C-01 | `DomainError` record: Code, Description, Type (default Failure), `None` | `Results/DomainErrorTests.ConstructorDefaultsTypeToFailure`, `FactoriesSetMatchingType`, `EqualityIsByValue`, `NoneHasEmptyCodeAndDescription` | - | covered |
| C-02 | `Result` / `Result<T>` invariants (success has no error, failure has error, value unreadable on failure) | `Results/ResultTests.SuccessIsSuccessWithNoError`, `SuccessOfTExposesValue` | `FailureIsFailureWithError`, `FailureWithNoneErrorThrows`, `GenericFailureWithNoneErrorThrows`, `FailureOfTExposesErrorAndValueThrows` | covered |
| C-03 | Implicit success operator | `Results/ResultTests.ImplicitOperatorWrapsValueAsSuccess` | `ImplicitOperatorWithNullIsNullValueFailure` | covered |
| C-04 | `Match` on `Result` and `Result<T>` | `Results/ResultExtensionsTests.MatchOnSuccessRunsSuccessBranch`, `MatchOfTOnSuccessPassesValue` | `MatchOnFailureRunsFailureBranchWithError`, `MatchOfTOnFailurePassesError`, `MatchWithNullDelegateThrows`, `MatchOfTWithNullDelegateThrows`, `MatchWithNullResultThrows` | covered |
| C-05 | `Entity<TId>` equality by ID (and type) | `Primitives/EntityTests.SameIdAndTypeAreEqual` | `DifferentIdAreNotEqual`, `SameIdDifferentTypeAreNotEqual`, `ComparisonWithNullIsNotEqual` | covered |
| C-06 | `AggregateRoot<TId>` collects domain events, clearable, exposed read-only | `Primitives/AggregateRootTests.RaiseCollectsEventsInOrder`, `ClearDomainEventsEmptiesCollection`, `DomainEventsCannotBeMutatedThroughTheExposedList` | `RaiseWithNullThrows` | covered |
| C-07 | `IDomainEvent`; events are records, past tense, carry IDs and `OccurredAt`; the 8 required events exist | `Conventions/DomainEventConventionTests.EverySpecifiedEventExists`, `EventsArePublicSealedRecords`, `EventNamesArePastTense`, `EventsCarryOccurredAt`, `EventsCarryAtLeastOneId` **(new)** | - | covered |
| C-08 | All strongly typed IDs live in Common as readonly record structs over `Guid` (19 types incl. `AiProviderConfigId.Instance`) | `Ids/StronglyTypedIdTests.FromRoundTripsGuid`, `NewCreatesUniqueNonEmptyIds`, `ToStringReturnsGuidText`, `AiProviderConfigIdInstanceIsFixedAndNonEmpty`; `Conventions/IdConventionTests.SpecifiedIdsExist`, `EveryIdIsAReadonlyRecordStructWrappingAGuid` **(new)** | `DifferentIdTypesWithSameGuidAreNotEqual`, `Conventions/IdConventionTests.IdTypesLiveOnlyInCommon` **(new)** | covered |
| C-09 | `Actor`: Human(UserId) or Agent; `UserId` only for Human | `ValueObjects/ActorTests.HumanHasKindHumanAndUserId`, `AgentHasKindAgentAndNoUserId`, `CreateHumanWithUserIdSucceeds`, `CreateAgentWithoutUserIdSucceeds` | `HumanWithEmptyUserIdThrows`, `CreateHumanWithoutUserIdFails`, `CreateHumanWithEmptyUserIdFails`, `CreateAgentWithUserIdFails`, `CreateWithUnknownKindThrows` | covered |
| C-10 | `TokenUsage`: input/output/total, non-negative, `Add` | `ValueObjects/TokenUsageTests.CreateValidValuesComputesTotal`, `AddSumsInputAndOutput`, `AddZeroIsIdentity`, `AddDoesNotMutateOperands` | `CreateNegativeValueFails`, `CreateTotalOverflowingFails`, `AddOverflowThrows`, `AddNullThrows` | covered |
| C-11 | `EncryptedSecret` holds ciphertext only, never leaks it | `ValueObjects/EncryptedSecretTests.CreateWithCiphertextSucceeds`, `ToStringDoesNotLeakCiphertext` | `CreateEmptyCiphertextFails` | covered |
| C-12 | `IUnitOfWork` in Common, no implementation in the domain | `Primitives/UnitOfWorkTests.SaveChangesAsyncCanBeCalledWithoutToken`; `Conventions/PortConventionTests.UnitOfWorkLivesInCommonPrimitives`, `DomainContainsNoRepositoryImplementations` **(new)** | - | covered |
| C-13 | D7 `Score` restricted to {1,2,3,5,8,13} | `ValueObjects/ScoreTests.CreateAllowedValueSucceeds`, `AllowedValuesAreTheFibonacciScale` | `CreateDisallowedValueFails` | covered |
| C-14 | `TaskNumber` (>0), `BranchName` (valid git ref), `Role` = Admin / Member only | `ValueObjects/TaskNumberTests.CreatePositiveValueSucceeds`, `BranchNameTests.CreateValidNameSucceeds`, `RoleTests.RoleHasAdminAndMemberOnly` | `TaskNumberTests.CreateNonPositiveValueFails`, `BranchNameTests.CreateInvalidNameFails`, `CreateTooLongFails` | covered |
| C-15 | `ReadyRefinement` only obtainable from a Ready round (internal factory, no forging) | `ValueObjects/ReadyRefinementTests.ReadyRoundProducesProofCarryingItsParts` | `RoundThatIsNotReadyProducesNoProof`, `FactoryIsNotPublic` | covered |

## Cross-cutting design conventions - `Common/Conventions/`, `Common/Results/`

| ID | Rule | Success | Failure | Status |
|---|---|---|---|---|
| G-01 | Namespace = folder; modules are exactly Common, Identity, Projects, Tasks, Agents | `Conventions/SourceLayoutConventionTests.NamespaceMatchesFolder`, `ModulesAreTheSpecifiedFolders` **(new)** | same (fails on any mismatch) | covered |
| G-02 | One public type per file, file-scoped namespaces | `Conventions/SourceLayoutConventionTests.EachFileDeclaresAtMostOnePublicType`, `FilesUseFileScopedNamespaces`, `SourceFilesAreFound` **(new)** | same | covered |
| G-03 | Aggregate roots inherit `AggregateRoot<TId>`; children inherit `Entity<TId>`; exact set of roots/children | `Conventions/EntityConventionTests.AggregateRootsAreExactlyTheSpecifiedRoots`, `ChildEntitiesAreEntitiesAndNeverAggregateRoots`, `EntitiesAreSealed` **(new)** | same | covered |
| G-04 | Private setters, no public ctor, private parameterless ctor (ORM), collections as `IReadOnlyList` (not castable to `List<T>`) | `Conventions/EntityConventionTests.EntitiesHaveNoPublicSetters`, `EntitiesExposeNoPublicConstructors`, `EntitiesHaveAPrivateParameterlessConstructorForTheFutureOrm`, `EntitiesExposeCollectionsOnlyAsReadOnlyLists` **(new)**; per-type `*CannotBeMutatedThroughTheExposedList` (`TeamTests`, `ProjectAccessTests`, `UserRefreshTokenTests`, `RefinementRoundTests`, `AgentRunLifecycleTests`, `AggregateRootTests`) | same | covered |
| G-05 | Factories are static, return `Result<T>` (never the bare aggregate) | `Conventions/FactoryConventionTests.EveryAggregateRootIsCreatedThroughAStaticFactoryReturningAResult` **(new)** | `FactoriesNeverReturnTheAggregateDirectly` **(new)** | covered |
| G-06 | Time is never read in the domain (methods take `now`) | `Conventions/DependencyConventionTests.DomainNeverReadsTheSystemClock` (IL scan), `FactoryConventionTests.FactoriesNeverTakeTheClockOnlyAnExplicitNow` **(new)** | `DependencyConventionTests.ClockReadScannerDetectsUtcNowCalls` (proves the scanner can fail) **(new)** | covered |
| G-07 | Secrets opaque; domain never hashes/encrypts | `Identity/Users/PasswordHashTests.ToStringDoesNotLeakTheHash`, `EncryptedSecretTests.ToStringDoesNotLeakCiphertext`; `DependencyConventionTests.DomainReferencesOnlyTheBclAndDependencyInjectionAbstractions` **(new)** | `PasswordHashTests.CreateEmptyFails`, `EncryptedSecretTests.CreateEmptyCiphertextFails` | covered |
| G-08 | Repository port per aggregate root (`GetByIdAsync`, `AddAsync` + queries), in the aggregate's folder; async | `Conventions/PortConventionTests.EveryAggregateRootHasARepositoryPortInItsOwnNamespace`, `RepositoryPortsOfRootsWithAnIdExposeGetByIdAndAdd`, `PortsAreAsynchronous` **(new)** | same | covered |
| G-09 | Modules depend only on themselves and Common (signature-level) | `Conventions/DependencyConventionTests.ModulesDependOnlyOnThemselvesAndCommon`, `CommonDoesNotDependOnAnyOtherModule` **(new)** | same | covered |
| G-10 | Out of scope stays out: no NuGet beyond DI abstractions, no EF, no implementations | `Conventions/DependencyConventionTests.DomainReferencesOnlyTheBclAndDependencyInjectionAbstractions`, `PortConventionTests.DomainContainsNoRepositoryImplementations` **(new)** | same | covered |
| G-11 | `AddDomain` DI hook | `DomainServiceCollectionExtensionsTests.AddDomainReturnsTheSameCollectionForChaining`, `AddDomainRegistersNothingBecauseTheDomainHasNoImplementations` **(new)** | - | covered |
| G-12 | Error catalogs: code `Module.Reason`, unique, described, one per module | `Results/ErrorCatalogTests.CatalogIsStaticAndHoldsOnlyDomainErrors`, `CodesUseTheModuleReasonFormatWithTheCatalogPrefix`, `CodesAreUniqueAcrossEveryCatalog`, `EveryErrorHasAKnownErrorType` **(new, all 6 catalogs)**; `Identity/IdentityErrorsTests`, `Tasks/TaskErrorsTests` | same | covered |
| G-13 | Anticipated failures return `Result`; exceptions only for programming errors | e.g. `UserCreateTests.CreateEmailTakenFails` (Result) vs `CreateWithUndefinedRoleIsAProgrammingError` (throw); `RefinementRoundTests.CreateThrowsForInvalidCounters`; `AgentRunLifecycleTests.QueueThrowsForProgrammingErrors` | same | covered |

## Identity - `Identity/`

| ID | Rule | Success | Failure | Status |
|---|---|---|---|---|
| I-01 | `User` fields: Email (VO, lowercase, validated), DisplayName, PasswordHash, Role, IsActive, CreatedAt | `Users/UserCreateTests.CreateByActiveAdminBuildsActiveUserAndRaisesUserCreated`; `EmailTests.CreateValidInputNormalizesToTrimmedLowercase`; `DisplayNameTests.CreateValidInputTrims`; `PasswordHashTests.CreateKeepsValueUntouched` | `EmailTests.CreateInvalidInputFails`, `CreateLocalPartTooLongFails`, `CreateTotalLengthTooLongFails`; `DisplayNameTests.CreateInvalidInputFails`, `CreateTooLongFails` | covered |
| I-02 | Users are created only by an active Admin | `UserCreateTests.CreateByActiveAdminBuildsActiveUserAndRaisesUserCreated` (Admin and Member roles) | `CreateByMemberFails`, `CreateByInactiveAdminFails`, `CreateReportsCreatorErrorBeforeEmailTaken`, `CreateNullCreatorThrows`, `CreateWithUndefinedRoleIsAProgrammingError` | covered |
| I-03 | Email unique (`emailTaken` into the synchronous factory) | `UserCreateTests.CreateByActiveAdminBuildsActiveUserAndRaisesUserCreated` (emailTaken false) | `CreateEmailTakenFails` | covered |
| I-04 | Approved: `CreateInitialAdmin` bootstrap (Admin, active, event with self as creator) | `UserCreateTests.CreateInitialAdminBuildsActiveAdminAndRaisesUserCreatedWithSelfAsCreator` | `CreateInitialAdminEmailTakenFails` | covered |
| I-05 | `UserCreated` event carries ids, role, `OccurredAt` | `UserCreateTests.CreateByActiveAdminBuildsActiveUserAndRaisesUserCreated` | - | covered |
| I-06 | Deactivate / Reactivate | `Users/UserLifecycleTests.DeactivateMemberMarksInactive`, `ReactivateInactiveUserMakesItActive` | `DeactivateAlreadyInactiveFails`, `ReactivateActiveUserFails` | covered |
| I-07 | Approved: last-admin guard on Deactivate | `UserLifecycleTests.DeactivateAdminWhenAnotherAdminExistsSucceeds` | `DeactivateLastAdminFailsAndStaysActive`, `DeactivateFailureLeavesTokensUntouched` | covered |
| I-08 | `ChangeRole`; cannot remove the last Admin (count parameter); same-role no-op; a real change revokes every refresh token (U4) | `UserLifecycleTests.ChangeRolePromotesMember`, `ChangeRoleDemotesAdminWhenAnotherAdminExists`, `ChangeRoleSameRoleIsNoOpEvenForLastAdmin`, `ChangeRoleInactiveAdminIsNotTheLastActiveAdmin`; `UserSessionRevocationTests.ChangingTheRoleRevokesEveryActiveRefreshToken`, `DemotingAnAdminRevokesTheirTokensWhenAnotherAdminExists`, `ChangingToTheSameRoleRevokesNothing`; `RefreshAfterSessionChangeTests.RefreshWithATokenIssuedBeforeARoleChangeIsRefused` | `ChangeRoleDemotingLastAdminFailsAndKeepsRole`, `ChangeRoleWithUndefinedRoleIsAProgrammingErrorAndKeepsRole`, `UserSessionRevocationTests.ARefusedLastAdminDemotionRevokesNothing` | covered |
| I-09 | `ChangePassword` stores the new hash and revokes every refresh token (U4) | `UserLifecycleTests.ChangePasswordReplacesHash`; `UserSessionRevocationTests.ChangingThePasswordRevokesEveryActiveRefreshToken`; `RefreshAfterSessionChangeTests.RefreshWithATokenIssuedBeforeAPasswordChangeIsRefused` | `ChangePasswordInactiveUserFailsAndKeepsHash`, `ChangePasswordNullThrows`, `UserSessionRevocationTests.ARefusedPasswordChangeOfAnInactiveUserRevokesNothingMore` | covered |
| I-09a | Deactivate keeps revoking; Refresh refuses inactive users; reactivation does not restore sessions (U4) | `UserSessionRevocationTests.DeactivatingStillRevokesEveryRefreshToken`, `ReactivatingDoesNotRestoreSessions`; `RefreshAfterSessionChangeTests.RefreshAfterANoOpRoleChangeStillWorks` | `RefreshAfterSessionChangeTests.RefreshOfAnInactiveUserIsRefusedEvenWithAnUnrevokedToken`, `AuthServiceTests.RefreshOfADeactivatedUserFailsWithUserInactive` | covered |
| I-09b | ProjectAccess guard: Admin always, Member needs a granted team, else the resource's 404 (U3, ADR 0074) | `ProjectAccessGuardTests.AccessibleProjectIsReturned`, `AccessibleTaskIsReturnedWithItsProject`; Api.Tests `ProjectAccessTruthTableTests.GuardAndHasAccessAgreeOnTheTruthTable`, `ARevokedGrantTakesEffectOnTheNextCall` | `ProjectAccessGuardTests.InaccessibleProjectIsNotFoundNotForbidden`, `MissingProjectIsNotFound`, `TaskOfAnInaccessibleProjectIsNotFoundWithTheTaskCode`, `MissingTaskIsNotFound`, `TaskWhoseProjectRowIsMissingIsNotFound` | covered |
| I-09c | Authorization levels equal `x-authz` for all 64 operations; ProjectAccess operations are guard-covered or pending (U3, ADR 0072) | Api.Tests `AuthorizationParityTests.EveryActionsEffectiveLevelEqualsItsXAuthz`, `EveryOperationMatchesExactlyOneControllerActionByRouteName` | `AuthorizationParityTests.EveryProjectAccessOperationIsCoveredByTheGuardOrExplicitlyPending`, `PendingOperationsAreStill501AndCoveredOnesAreImplemented`; `ProblemAuthorizationResultHandlerTests.AMemberOnAnAdministratorActionGets403ProblemJsonAuthAdminRequired` | covered |
| I-09d | Shared errors `UserNotFound`, `PasswordPolicy`, `CurrentPasswordIncorrect`, team `Common.NotFound` (B3) | `SharedIdentityErrorsTests.ErrorHasTheContractCodeAndKind` | - | covered |
| I-17 | Teams (U6): CreateTeam name 1-100 and unique (409), ListTeams/GetTeam visibility (admin all, member own, else 404), AddTeamMember (user must exist 404, inactive allowed, duplicate 409), RemoveTeamMember (not a member 404) | `Teams/Commands/TeamCommandsTests` (create, add, remove), `Teams/Queries/TeamQueriesTests` | every error branch of the same classes, incl. save race -> 409 | covered |
| I-18 | Projects (U7): CreateProject (name, key, description rules, key unique 409, no access at start), Archive/Unarchive (admin only, domain conflicts), Grant/Revoke (team exists 404, duplicate/missing grant), GetProject/ListProjectAccess/ListProjectMembers through the guard (404 when missing or inaccessible, cursor 400) | `Projects/Commands/ProjectCommandsTests`, `Projects/Queries/ProjectDetailQueriesTests`; `Api.Tests/Http/TeamsAndProjectsMappingTests` | every error branch of the same classes | covered |
| I-19 | KNOWN LIMITATION (U6 DECISION): an assignee who loses project access (grant revoked or removed from the team) keeps the assignment; no cascade. They cannot read or write the task, and `AssignTask` refuses a new assignee without access (`Tasks.AssigneeNotAccessible`) | `ProjectCommandsTests.RevokeRemovesTheGrant` (revoke leaves tasks untouched: the service never loads tasks) | - | known limitation |
| I-10 | RefreshToken `Issue`; inactive users cannot get tokens | `Users/UserRefreshTokenTests.IssueActiveUserAddsActiveToken`, `TokenIsInactiveFromItsExpiryInstant` | `IssueInactiveUserFails`, `IssueEmptyHashFails`, `IssueExpiryNotInFutureFails` | covered |
| I-11 | `Rotate`: revokes old, links replacement | `UserRefreshTokenTests.RotateRevokesOldTokenLinksReplacementAndAddsNewActiveToken` | `RotateUnknownTokenFails`, `RotateExpiredTokenFailsAndChangesNothing`, `RotateAlreadyRotatedTokenIsReuseAndFailsWithTokenRevoked`, `RotateInactiveUserFails`, `RotateInvalidReplacementFailsAndKeepsOldTokenUsable` | covered |
| I-12 | `RevokeAll` (idempotent, keeps earlier revocations); reuse detection kills the chain | `UserRefreshTokenTests.RevokeAllRevokesEveryTokenOnce`, `RevokeAllKeepsEarlierRevocationAndReplacementLink`, `ReuseDetectionThenRevokeAllKillsTheWholeChain`, `RevokeAllWithoutTokensDoesNothing` | - (void operation, no failing input) | covered |
| I-13 | Deactivate revokes all tokens; Reactivate does not revive them | `UserLifecycleTests.DeactivateRevokesAllRefreshTokens`, `ReactivateDoesNotRestoreRevokedTokens` | `DeactivateFailureLeavesTokensUntouched` | covered |
| I-14 | `Team` Name unique (`nameTaken` into factory), `TeamCreated` | `Teams/TeamTests.CreateValidInputBuildsEmptyTeamAndRaisesTeamCreated`; `TeamNameTests.CreateValidInputTrims`, `CreateMaxLengthSucceeds` | `TeamTests.CreateNameTakenFailsWithoutEvent`, `CreateNullNameThrows`; `TeamNameTests.CreateInvalidInputFails`, `CreateTooLongFails` | covered |
| I-15 | `AddMember` / `RemoveMember`, no duplicates, `JoinedAt` | `TeamTests.AddMemberRecordsMemberWithJoinTime`, `AddMemberDifferentUsersAreAllKept`, `RemoveMemberRemovesOnlyThatMember`, `RemovedMemberCanRejoin` | `AddMemberDuplicateFailsAndKeepsSingleMember`, `AddMemberEmptyUserIdThrows`, `RemoveMemberNotInTeamFails` | covered |
| I-16 | D4 one global role per user, Admin superset of Member | `Projects/Projects/ProjectRepositoryLinkTests.LinkAsAdminSetsLink` (Admin without team access passes a Member-level check); `ProjectAccessTests.GrantAccessAsAdminAddsAccessAndRaisesEvent`; `RoleTests.RoleHasAdminAndMemberOnly` | `ProjectAccessTests.GrantAccessAsMemberFails` | covered |

## Projects - `Projects/Projects/`

| ID | Rule | Success | Failure | Status |
|---|---|---|---|---|
| P-01 | `Project` fields: Name, Key, Description, CreatedAt, Archived, counter; `ProjectCreated` | `ProjectCreateTests.CreateInitialisesState`, `CreateRaisesProjectCreated`, `CreateNullDescriptionBecomesEmpty`, `CreateWithDescriptionAtMaxLengthSucceeds`; `ProjectNameTests.CreateTrimsValue`, `CreateAtMaxLengthSucceeds` | `CreateWithTooLongDescriptionFails`, `CreateRejectsNullName`, `CreateRejectsNullKey`; `ProjectNameTests.CreateBlankFails`, `CreateTooLongFails` | covered |
| P-02 | Key = 2-10 uppercase letters | `ProjectKeyTests.CreateValidKeySucceeds` (2, 4, 10 chars) | `CreateInvalidKeyFails` (null, empty, 1, 11, lowercase, mixed, digit, dash, space, non-ASCII) | covered |
| P-03 | Key unique (`keyTaken`) | `ProjectCreateTests.CreateInitialisesState` | `CreateWhenKeyTakenFails` | covered |
| P-04 | Approved: `Project.Create` is not Admin-only | `ProjectCreateTests.CreateInitialisesState`; `ProjectArchivedRulesTests.CreationDoesNotRequireAnAdminRole` **(new)** | - | covered |
| P-05 | Archive / Unarchive | `ProjectArchiveTests.ArchiveMarksProjectArchived`, `UnarchiveRestoresProject` | `ArchiveTwiceFails`, `UnarchiveActiveProjectFails` | covered |
| P-06 | `ProjectAccess` Grant: Admin only, no duplicates, records GrantedBy/At, raises event (D1) | `ProjectAccessTests.GrantAccessAsAdminAddsAccessAndRaisesEvent`, `GrantAccessToSeveralTeamsSucceeds` | `GrantAccessAsMemberFails`, `GrantAccessTwiceToSameTeamFails` | covered |
| P-07 | `ProjectAccess` Revoke: Admin only | `ProjectAccessTests.RevokeAccessAsAdminRemovesAccessAndRaisesEvent` | `RevokeAccessAsMemberFailsAndKeepsAccess`, `RevokeAccessOfUnknownTeamFails` | covered |
| P-08 | Access evaluation by team membership (`HasAccess`) | `ProjectAccessTests.HasAccessIsTrueWhenAnyTeamHasGrant` | `HasAccessIsFalseWhenNoTeamHasGrant`, `HasAccessIsFalseForNoTeams`, `HasAccessRejectsNullTeams` | covered |
| P-09 | DECISION: grants and repository link still work on an archived project | `ProjectArchivedRulesTests.GrantAndRevokeStillWorkOnAnArchivedProject`, `RepositoryCanStillBeConfiguredOnAnArchivedProject` **(new)** | - | covered |
| P-10 | `RepositoryLink` (0..1) Link: Admin or Member with access | `ProjectRepositoryLinkTests.LinkAsAdminSetsLink`, `LinkAsMemberWithAccessSucceedsWithoutCredential`, `RelinkAfterUnlinkSucceeds` | `LinkAsMemberWithoutAccessFails`, `LinkTwiceFails`, `LinkRejectsNullArguments` | covered |
| P-11 | Update (keeps identity; new URL resets `LastSyncedAt`) | `ProjectRepositoryLinkTests.UpdateReplacesValuesAndKeepsLinkIdentity`, `UpdateWithSameUrlKeepsLastSyncedAt`, `UpdateWithNewUrlResetsLastSyncedAt` | `UpdateWithoutLinkFails`, `UpdateAsMemberWithoutAccessFailsAndKeepsLink`, `UpdateRejectsNullArguments` | covered |
| P-12 | Unlink | `ProjectRepositoryLinkTests.UnlinkAsAdminRemovesLink`, `UnlinkAsMemberWithAccessRemovesLink` | `UnlinkAsMemberWithoutAccessFailsAndKeepsLink`, `UnlinkWithoutLinkFails`, `UnlinkRejectsNullTeams` | covered |
| P-13 | Credential is an optional `EncryptedSecret`; `LastSyncedAt` via `RecordSync` | `ProjectRepositoryLinkTests.LinkAsAdminSetsLink` (credential), `LinkAsMemberWithAccessSucceedsWithoutCredential`, `RecordSyncSetsLastSyncedAt` | `RecordSyncWithoutLinkFails` | covered |
| P-14 | Repository URL validation | `RepositoryUrlTests.CreateValidUrlSucceeds` | `CreateInvalidUrlFails` | covered |
| P-15 | `NextTaskNumber` counter via `ReserveTaskNumber` (sequential, never reused) | `ProjectTaskNumberTests.ReserveReturnsSequentialNumbers`, `ReserveWorksAgainAfterUnarchive`; `ProjectArchivedRulesTests.ReservedNumbersAreNeverReusedAcrossArchiveCycles` **(new)** | - | covered |
| P-16 | Approved: `ReserveTaskNumber` fails on an archived project, counter untouched | `ProjectTaskNumberTests.ReserveWorksAgainAfterUnarchive` | `ReserveOnArchivedProjectFailsAndKeepsCounter` | covered |
| P-17 | Tasks get keys like "TP-42" (key + number; composed on read per A-3, no API in the domain) | `ProjectTaskKeyTests.ProjectKeyAndReservedNumberComposeIntoTheDisplayKey` **(new)**; `ProjectKeyTests.CreateValidKeySucceeds` (`ToString`), `TaskNumberTests.EqualityIsByValueAndToStringIsNumber` | - | covered |

## Tasks - `Tasks/`

| ID | Rule | Success | Failure | Status |
|---|---|---|---|---|
| T-01 | `TaskItem` carries the 12 fields + ProjectId, Number, Status, Position, Blocked; starts in Backlog | `TaskItems/TaskItemCreateTests.CreateStartsInBacklogWithGivenFields`, `CreateWithNullDescriptionUsesEmptyDescription` | `CreateWithoutTitleFails`, `CreateWithNullReporterThrows` | covered |
| T-02 | `TaskCreated` event | `TaskItemCreateTests.CreateRaisesTaskCreated` | - | covered |
| T-03 | Backlog -> ToDo by refinement via `PromoteToToDo(ReadyRefinement)`: round of this task, applies confirmed Score (the manual path is T-35) | `TaskItemPromoteTests.PromoteMovesBacklogToToDoAndAppliesConfirmedScore` | `PromoteWithRoundOfAnotherTaskFails`, `PromoteOutsideBacklogFails`, `PromoteNullRefinementThrows`; a not-Ready round cannot yield the proof: `ReadyRefinementTests.RoundThatIsNotReadyProducesNoProof`, `RefinementRoundTests.ToReadyRefinementFailsWhileOpen`, `ToReadyRefinementFailsWhenAnotherRoundIsNeeded` | covered |
| T-04 | ToDo -> Doing requires an Assignee | `TaskItemTransitionTests.StartDoingMovesToDoWithAssigneeToDoing` | `StartDoingWithoutAssigneeFails`, `StartDoingOutsideToDoFails` | covered |
| T-05 | Doing -> Review | `TaskItemTransitionTests.SendToReviewMovesDoingToReview` | `SendToReviewOutsideDoingFails` | covered |
| T-06 | Review -> Doing (rework) | `TaskItemTransitionTests.ReturnToDoingMovesReviewBackForRework` | `ReturnToDoingOutsideReviewFails` | covered |
| T-07 | Review -> Done sets `ResolvedAt` | `TaskItemTransitionTests.CompleteMovesReviewToDoneAndSetsResolvedAt` | `CompleteOutsideReviewFails` | covered |
| T-08 | Any non-Done -> Backlog (Backlog -> Backlog invalid) | `TaskItemTransitionTests.ReturnToBacklogFromAnyOpenStatus`, `ScoreSurvivesReturnToBacklog` | `ReturnToBacklogFromBacklogOrDoneFails` | covered |
| T-09 | Everything else fails with `InvalidTransition`; Done is terminal | `TaskItemTransitionTests.DoneIsTerminalForEveryMove`; per-method rejection theories above | same | covered |
| T-10 | `TaskStatusChanged` raised on every change (with From/To/actor), none on failure | each success test above asserts the event (`TaskItemPromoteTests`, `TaskItemTransitionTests`, `TaskItemEscalateTests`) | failing tests assert `Assert.Empty(task.DomainEvents)` | covered |
| T-11 | Approved: blocked tasks cannot move forward (Promote, Start, Review, Complete); may go back | `TaskItemBlockingTests.ClearedBlockAllowsMovingForwardAgain`, `ReturnToDoingIsAllowedWhileBlocked`; `TaskItemTransitionTests.BlockedTaskMayStillReturnToBacklog` | `TaskItemTransitionTests.StartDoingWhileBlockedFails`, `SendToReviewWhileBlockedFails`, `CompleteWhileBlockedFailsAndLeavesResolvedAtEmpty`; `TaskItemPromoteTests.PromoteWhileBlockedFails` | covered |
| T-12 | `Assign`; first assignment records no Reassignment and raises no event | `TaskItemAssignTests.AssignSetsAssigneeWithoutReassignmentOrEvent`, `AssignToAgentIsAllowed` | `AssignWhenAlreadyAssignedFails`, `AssignNullActorThrows` | covered |
| T-13 | `Reassign` Human -> Agent: non-empty note, branch, mandatory instruction; recorded as `Reassignment` child; `TaskReassigned` | `TaskItemReassignTests.HumanToAgentRecordsReassignmentAndEvent` | `ReassignWithoutContextNoteFails`, `ReassignWithoutAnyBranchFails`, `HumanToAgentWithoutInstructionFails` | covered |
| T-14 | `Reassign` in either direction (Agent -> Human, Human -> Human) needs note AND branch; instruction not required | `TaskItemReassignTests.AgentToHumanNeedsNoInstruction`, `HumanToHumanNeedsNoInstruction`; `TaskItemReassignDirectionTests.AgentToHumanUsesTheBranchAlreadySetOnTheTask`, `EveryReassignmentIsRecordedAsItsOwnChild` **(new)** | `TaskItemReassignDirectionTests.AgentToHumanWithoutContextNoteFails`, `AgentToHumanWithoutAnyBranchFails`, `HumanToHumanWithoutAnyBranchFails` **(new)** | covered |
| T-15 | Working branch provided or already set | `TaskItemReassignTests.ReassignKeepsExistingWorkingBranchWhenNoneProvided`, `ReassignWithNewBranchReplacesWorkingBranch` | `ReassignWithoutAnyBranchFails` | covered |
| T-16 | Approved: no reassign (or assign) in Done; needs an assignee; same assignee rejected | `TaskItemReassignTests.ReassignDoesNotChangeStatus` | `ReassignInDoneFails`, `AssignInDoneFails`, `ReassignWithoutAssigneeFails`, `ReassignToCurrentAssigneeFails`, `ReassignAgentToAgentFailsAsSameAssignee` | covered |
| T-17 | `FlagBlocked(reason)` keeps Assignee, raises `TaskBlocked` | `TaskItemBlockingTests.FlagBlockedStoresReasonKeepsAssigneeAndRaisesEvent`; `BlockReasonTests.CreateTrimsTextAndKeepsTimestamp` | `FlagBlockedWithoutReasonFails`, `FlagBlockedTwiceFails`, `FlagBlockedInDoneFails`; `BlockReasonTests.CreateWithoutTextFails` | covered |
| T-18 | `ClearBlock` (raises `TaskUnblocked`) | `TaskItemBlockingTests.ClearBlockRemovesBlockAndRaisesEvent` | `ClearBlockWhenNotBlockedFails` | covered |
| T-19 | `EscalateForMissingContext` -> Backlog keeping Assignee and Score; only from ToDo/Doing/Review | `TaskItemEscalateTests.EscalateMovesToBacklogKeepingAssigneeAndScore` | `EscalateFromBacklogOrDoneFails` | covered |
| T-20 | Comment: author, body, ReplyTo (same task), `CommentAdded` | `TaskItemCommentTests.AddCommentStoresCommentAndRaisesEvent`, `AddReplyReferencesExistingComment` | `AddCommentWithoutBodyFails`, `AddReplyToUnknownCommentFails` | covered |
| T-21 | Only the author edits a human comment (`EditedAt` set) | `TaskItemCommentTests.AuthorCanEditHumanComment` | `OtherHumanCannotEditComment`, `AgentCannotEditHumanComment`, `EditUnknownCommentFails`, `EditWithEmptyBodyFails` | covered |
| T-22 | Agent comments are immutable | - | `TaskItemCommentTests.AgentCommentIsImmutableEvenForTheAgent` | covered |
| T-23 | `TaskLink`: LinkType default RelatesTo, Blocks, DependsOn; remove | `TaskItemLinkTests.AddLinkDefaultsToRelatesTo`, `AddLinkKeepsGivenType`, `RemoveLinkDeletesIt`; `TaskItemEnumTests.LinkTypesAreRelatesToBlocksAndDependsOnWithRelatesToAsDefault` **(new)** | `AddLinkWithUnknownTypeThrows`, `RemoveUnknownLinkFails` | covered |
| T-24 | No self-links; no duplicates (same target + same type) | `TaskItemLinkTests.SameTargetWithAnotherTypeIsNotADuplicate` | `AddLinkToSelfFails`, `AddSameTargetAndTypeTwiceFails` | covered |
| T-25 | `Attachment` metadata: name, content type, size > 0, max via parameter, storage key, uploader | `TaskItemAttachmentTests.AddAttachmentStoresMetadata`, `AddAttachmentAtExactlyMaxSizeSucceeds` | `AddAttachmentAboveMaxSizeFails`, `AddAttachmentWithNonPositiveSizeFails`, `AddAttachmentWithMissingMetadataFails`, `AddAttachmentWithNonPositiveMaxThrows` | covered |
| T-26 | Task memory: `Checkpoint` (Decision/Progress/Blocker), append-only | `TaskItemMemoryTests.AddCheckpointAppendsEntry`, `CheckpointsKeepInsertionOrder`, `MemoryCollectionsAreReadOnlyViews`; `EntityConventionTests.AppendOnlyEntitiesDeclareNoPublicMethods`, `TaskItemOnlyAppendsToMemoryAndNeverEditsOrRemovesIt` **(new)** | `AddCheckpointWithoutNoteFails`, `AddCheckpointWithUnknownKindThrows` | covered |
| T-27 | Task memory: `TaskSummary` per run (Body, Outcome), append-only | `TaskItemMemoryTests.AddSummaryAppendsEntry`, `EachRunAddsItsOwnSummary` | `AddSummaryWithoutBodyFails`, `AddSummaryWithUnknownOutcomeThrows` | covered |
| T-28 | `ActivityEntry`: separate aggregate, factory only, no mutators, Actor / Type / Data / TokenUsage? / OccurredAt | `Activity/ActivityEntryTests.CreateStoresAllFields`, `CreateAllowsMissingTokenUsage`, `CreateRaisesNoDomainEvents`, `EntryExposesNoPublicSetters`; `ActivityTypeTests.EntryHasNoPublicConstructorSoTheFactoryIsTheOnlyWayIn` **(new)** | `CreateWithoutDataFails`, `CreateWithUnknownTypeThrows`, `CreateWithNullActorThrows` | covered |
| T-29 | `ActivityType` covers creation, status, assignment, comment, refinement, agent-run events | `Activity/ActivityTypeTests.TypesCoverCreationStatusAssignmentCommentRefinementAndAgentRunEvents`, `EveryTypeCanBeRecorded` **(new)** | `ActivityEntryTests.CreateWithUnknownTypeThrows` | covered |
| T-30 | Approved: `Position` is a decimal ordering, `Move` rejected on Done | `TaskItemCreateTests.MoveChangesPositionAndUpdatedAt` | `MoveFailsWhenTaskIsDone` | covered |
| T-31 | `TaskStatus` = Backlog, ToDo, Doing, Review, Done (D5 fixed columns) | `TaskItemEnumTests.StatusesAreTheFiveFixedColumnsInBoardOrder` **(new)** | - | covered |
| T-32 | `TaskSummary` outcomes / `CheckpointKind` value lists | `TaskItemEnumTests.CheckpointKindsAreDecisionProgressAndBlocker`, `SummaryOutcomesAreCompletedPartialAndFailed` **(new)** | - | covered |
| T-33 | Escalating a blocked task for missing context keeps the existing block (ADR 0017) | `TaskItemEscalateTests.EscalateWhileBlockedKeepsTheBlock` **(new)** | - | covered |
| T-34 | Board drag policy `TaskTransitions.ForDrag`: one command per (from, to); Backlog -> ToDo maps to `PromoteManually` (ADR 0069, supersedes ADR 0015); Done terminal (ADR 0016) | `TaskTransitionsTests.ForDragMatchesTheTableForEveryPair`, `DragFromBacklogToToDoIsAManualPromotion` | `BacklogCanOnlyGoToToDoByDrag`, `DoneIsTerminalAndSameColumnIsNotATransition`, `UnknownStatusIsAProgrammingError` | covered |
| T-35 | Manual promotion `PromoteManually(score, by, now)`: only from Backlog, human actor, not blocked; sets Score, raises `TaskStatusChanged` (ADR 0069) | `TaskItemManualPromotionTests.PromoteManuallyMovesBacklogToToDoSetsScoreAndRaisesStatusChanged` | `PromoteManuallyOutsideBacklogFails`, `PromoteManuallyByTheAgentFails`, `PromoteManuallyWhileBlockedFails`, `StatusIsCheckedBeforeActorAndActorBeforeBlock`, `PromoteManuallyRequiresAnActor` | covered |
| T-36 | `EditDetails(title, description, now)`: refused in Done, title required/trimmed/at most 200, description trimmed (null = empty) at most 20000, no event (ADR 0071) | `TaskItemEditDetailsTests.EditDetailsTrimsAndStoresTitleAndDescriptionWithoutRaisingEvents`, `NullDescriptionBecomesEmpty`, `EditDetailsIsAllowedInEveryOpenStatus`, `TitleLengthIsMeasuredAfterTrimming` | `EditDetailsInDoneFailsAndChangesNothing`, `EmptyTitleFailsAndChangesNothing`, `TitleLongerThanTheLimitFailsButTheLimitItselfPasses`, `DescriptionLongerThanTheLimitFailsAndChangesNothing` | covered |
| T-37 | New task errors: `ManualPromotionRequiresHuman`, `ScoreRequired`, `ScoreNotAllowed`, `TitleTooLong`, `DescriptionTooLong`, `AssigneeNotAccessible`; concurrency errors (ADR 0070) | `TaskErrorsTests.NewErrorsHaveStableCodesAndKinds`, `ConcurrencyErrorsTests` | - | covered |

## Agents - `Agents/`

| ID | Rule | Success | Failure | Status |
|---|---|---|---|---|
| A-01 | `AiProviderConfig`: Admin only (Configure and Update) | `Providers/AiProviderConfigTests.ConfigureCommercialSucceedsWithApiKey`, `UpdateReplacesValuesAndRaisesEvent` | `ConfigureFailsWhenActorIsNotAdmin`, `UpdateFailsForMemberAndLeavesStateUnchanged`, `ConfigureFailsWhenActorIdIsEmpty`; `AiProviderConfigRulesTests.ConfigureFailureRaisesNoEventBecauseNothingIsBuilt` **(new)** | covered |
| A-02 | Commercial requires `ApiKey` | `AiProviderConfigTests.ConfigureCommercialSucceedsWithApiKey` | `ConfigureFailsForCommercialWithoutApiKey`, `UpdateFailsWhenSwitchingToCommercialWithoutKey` | covered |
| A-03 | Approved: Ollama requires `Endpoint` (key optional) | `AiProviderConfigTests.ConfigureOllamaSucceedsWithEndpointAndNoKey`; `AiProviderConfigRulesTests.ConfigureOllamaMayKeepAnApiKey` **(new)** | `AiProviderConfigTests.ConfigureFailsForOllamaWithoutEndpoint`; `AiProviderConfigRulesTests.UpdateSwitchingToOllamaWithoutEndpointFailsAndKeepsKind` **(new)** | covered |
| A-04 | `Endpoint?` optional otherwise, absolute http(s) only | `AiProviderConfigRulesTests.ConfigureCommercialAcceptsAnOptionalEndpoint` **(new)** | `AiProviderConfigTests.ConfigureFailsWhenEndpointIsNotHttp`, `ConfigureFailsWhenEndpointIsRelative` | covered |
| A-05 | Model non-empty, `MaxTokensPerRun` > 0 | `AiProviderConfigRulesTests.ConfigureStoresMaxTokensPerRunAndTheConfiguringAdmin` **(new)** | `AiProviderConfigTests.ConfigureFailsWhenModelIsBlank`, `ConfigureFailsWhenMaxTokensIsNotPositive`; `AiProviderConfigRulesTests.UpdateWithBlankModelFailsAndKeepsState`, `UpdateWithNonPositiveMaxTokensFailsAndKeepsState` **(new)** | covered |
| A-06 | Approved: single instance (`AiProviderConfigId.Instance`, `GetAsync()` port, no `GetByIdAsync`); D6 global | `AiProviderConfigTests.ConfigureCommercialSucceedsWithApiKey` (Id == Instance); `AiProviderConfigRulesTests.ConfigurationIsASingletonIdentity`; `PortConventionTests.AiProviderConfigPortIsSingletonShaped` **(new)** | - | covered |
| A-07 | Unknown `ProviderKind` is a programming error | - | `AiProviderConfigRulesTests.ConfigureWithUnknownProviderKindIsAProgrammingError` **(new)** | covered |
| A-08 | Approved: events carry Actor (`AiProviderConfigChanged`); ApiKey never exposed | `AiProviderConfigTests.ConfigureRaisesChangedEvent`, `ApiKeyDoesNotExposeCiphertextInToString` | - | covered |
| A-09 | `RefinementRound` creation: RoundNumber, ProposedScore, Questions, Open outcome | `Refinement/RefinementRoundTests.CreateStartsOpenWithNumberedRoundAndQuestions` | `CreateFailsWithoutTask`, `CreateFailsWithoutProposedScore`, `CreateFailsWhenQuestionTextIsBlank`, `CreateFailsWhenQuestionCommentIsMissing`, `CreateThrowsForInvalidCounters` | covered |
| A-10 | Max rounds per task is a parameter (default 3); exceeding -> `MaxRoundsReached` | `RefinementRoundTests.CreateAllowsLastRoundBelowCustomMax`; `RefinementRoundLimitTests.DefaultMaximumIsThreeRounds`, `ThirdRoundIsAllowedUnderTheDefaultMaximum` **(new)** | `RefinementRoundTests.CreateFailsWhenMaxRoundsAlreadyReached`, `CreateFailsWhenCustomMaxIsReached`; `RefinementRoundLimitTests.FourthRoundFailsUnderTheDefaultMaximum` **(new)** | covered |
| A-11 | `AnswerQuestion` links the answer comment (once, only while Open) | `RefinementRoundTests.AnswerQuestionLinksAnswerComment` | `AnswerQuestionFailsForUnknownQuestion`, `AnswerQuestionFailsWhenAlreadyAnswered`, `AnswerQuestionFailsWithoutAnswerComment`, `AnswerQuestionFailsWhenRoundIsNotOpen`; `RefinementRoundLimitTests.AnswerQuestionFailsOnceTheRoundIsReady` **(new)** | covered |
| A-12 | `Evaluate` only when all questions answered; Ready copies proposal into ConfirmedScore | `RefinementRoundTests.EvaluateReadyCopiesProposalIntoConfirmedScoreAndRaisesEvent`, `EvaluateNeedsAnotherRoundKeepsScoreUnconfirmed`, `EvaluateWorksImmediatelyForRoundWithoutQuestions` | `EvaluateFailsWhileQuestionsAreUnanswered`, `EvaluateFailsForInvalidVerdict`, `EvaluateFailsWhenAlreadyEvaluated`; `RefinementRoundLimitTests.FailedEvaluationDoesNotMarkTheRoundEvaluated` **(new)** | covered |
| A-13 | `ConfirmScore` by a human may change the proposal (only while Ready) | `RefinementRoundTests.ConfirmScoreLetsHumanOverrideProposal`, `ToReadyRefinementReturnsConfirmedScoreOfReadyRound` | `ConfirmScoreFailsWhenRoundIsNotReady`, `ConfirmScoreFailsWithoutHumanUser`, `ConfirmScoreFailsWithoutValidScore`; `RefinementRoundLimitTests.ConfirmScoreFailsWhenAnotherRoundIsNeeded` **(new)** | covered |
| A-14 | `RefinementRoundEvaluated` event | `RefinementRoundTests.EvaluateReadyCopiesProposalIntoConfirmedScoreAndRaisesEvent`; `RefinementRoundLimitTests.EvaluateRaisesOneEventPerRound` **(new)** | `EvaluateFailsWhileQuestionsAreUnanswered` (no event) | covered |
| A-15 | `AgentRun` queued with kind, task, token budget (> 0), zero usage | `Runs/AgentRunLifecycleTests.QueueCreatesQueuedRunWithZeroUsage` | `QueueFailsWhenBudgetIsNotPositive`, `QueueFailsWithoutTask`, `QueueThrowsForProgrammingErrors` | covered |
| A-16 | Status machine Queued -> Running -> Succeeded / Failed / Escalated / Cancelled | `AgentRunLifecycleTests.StartMovesToRunningAndRaisesEvent`, `AnalystRunSucceedsWithoutProposal`, `FailStoresReasonAndFinishes`, `CancelWorksFromQueued`, `CancelWorksFromRunning`, `EscalateFromRunningSetsEscalatedWithReason` | `StartFailsWhenAlreadyRunning`, `QueuedRunCannotSucceed`, `QueuedRunCannotFail`, `EscalateFailsWhenQueued`, `FailRequiresReason`, `EscalateFailsWithoutReason` | covered |
| A-17 | Terminal states are final | `AgentRunLifecycleTests.ActiveRunsAreNotTerminal` | `TerminalStatesAreFinal`, `EscalateFailsWhenAlreadyTerminal`; `AgentRunPipelineTests.EscalatedRunCannotRecordMoreStages` | covered |
| A-18 | `AgentRunStatusChanged` raised on every status change (From/To/Actor/usage/time) | `Runs/AgentRunStatusEventTests.StartRaisesQueuedToRunningByTheAgent`, `SucceedRaisesRunningToSucceededWithTheAccumulatedUsage`, `FailRaisesRunningToFailed`, `EscalateRaisesRunningToEscalated`, `CancelRaisesToCancelledByTheGivenActor`, `QueuingRaisesNoStatusChange` **(new)**; `AgentRunLifecycleTests.CancelEventCarriesTheCancellingActor` | `AgentRunStatusEventTests.FailedTransitionRaisesNoEvent` **(new)** | covered |
| A-19 | TokenUsage accumulates; exceeding the budget escalates the run with `EscalationKind.TokenBudget` (D3b) | `Runs/AgentRunTokenTests.AddUsageAccumulates`, `AddUsageAllowsReachingBudgetExactly`, `RecordStageCountsItsUsageTowardsTheBudget` | `AddUsageEscalatesWithTokenBudgetWhenBudgetWouldBeExceeded`, `AddUsageEscalatesWhenSingleUsageExceedsBudget`, `AddUsageFailsWhenRunIsQueued`, `RecordStageEscalatesWhenItsUsageExceedsBudgetAndRecordsNothing`, `AddUsageRejectsNull` | covered |
| A-20 | Pipeline runs hold `StageExecution`s in order Planner -> Architect -> Implementer -> Reviewer -> Tester; Analyst has none | `AgentRunPipelineTests.HappyPathWalksEveryStageOnce`, `RecordStageStoresExecutionDetails`; `ReviewFindingKindsTests.PipelineStagesFollowThePlannerToTesterOrder` **(new)** | `RecordStageFailsOnAnalystRun`, `RecordStageFailsForStageOutOfOrder`, `RecordStageFailsWhenRunIsNotRunning`, `RecordStageFailsOnceAllStagesPassed`, `RecordStageFailsWithoutOutput`, `RecordStageRejectsUnknownOutcome`, `RecordStageRejectsNullUsage` | covered |
| A-21 | Reviewer bounce with a design/pattern item -> restart at Architect, otherwise Implementer | `AgentRunPipelineTests.ReviewerBounceWithDesignFindingRestartsAtArchitect`, `ReviewerBounceWithPatternFindingRestartsAtArchitect`, `ReviewerBounceWithOtherFindingRestartsAtImplementer`, `ReviewerBounceWithoutFindingsRestartsAtImplementer`; `ReviewFindingKindsTests.KindsAreFlagsWithNoneDesignPatternOther` **(new)** | `FindingsAreOnlyAllowedOnReviewerBounce`, `RecordStageRejectsUndefinedFindingBits` | covered |
| A-22 | Tester bounce -> Implementer (TestCycles) | `AgentRunPipelineTests.TesterBounceRestartsAtImplementerAndCountsTestCycle` | `OnlyReviewerAndTesterCanBounce` | covered |
| A-23 | Each loop counter max N (default 3) -> Escalated; ReviewCycles / TestCycles / TotalStageExecutions / Cycle numbering | `AgentRunPipelineTests.DefaultLoopMaximumIsThree`, `CycleNumbersGrowPerStageKind`, `HappyPathWalksEveryStageOnce`; `Runs/RunLimitsTests.DefaultsAreThreeThreeAndTwenty`, `CreateKeepsCustomValues` | `ReviewerBounceBeyondMaximumEscalatesTheRun`, `TesterBounceBeyondMaximumEscalatesTheRun`; `RunLimitsTests.CreateFailsWhenAnyLimitIsBelowOne` | covered |
| A-24 | Approved: global stage cap (default 20) -> Escalated | `AgentRunPipelineTests.GlobalStageCapDoesNotEscalateWhenLastAllowedStageCompletesThePipeline` | `GlobalStageCapEscalatesWhenPipelineIsStillIncomplete`, `DefaultGlobalCapIsTwentyStageExecutions` | covered |
| A-25 | Approved: Blocked stage => Escalated | `AgentRunPipelineTests.HappyPathWalksEveryStageOnce` (non-blocked path stays Running) | `BlockedStageEscalatesTheRun` (all five stages) | covered |
| A-26 | `ChangeProposal` (0..1): Plan, DesignNotes, Patch, TestSummary; only a Succeeded Pipeline run has one | `AgentRunLifecycleTests.PipelineRunSucceedsWithProposalAfterTesterPassed`; `AgentRunStatusEventTests.OnlyASucceededPipelineRunHasAProposal` **(new)**; `ChangeProposalTests.CreateKeepsAllFields`, `CreateAllowsMissingNotesAndSummary` | `AnalystRunCannotCarryProposal`, `PipelineRunNeedsProposalToSucceed`, `PipelineRunCannotSucceedBeforeTesterPassed`; `ChangeProposalTests.CreateFailsWithoutPlanOrPatch` | covered |
| A-27 | Approved: `Cancel(Actor)` puts the cancelling actor on the event; public `Escalate(kind, reason, now)` from Running | `AgentRunLifecycleTests.CancelEventCarriesTheCancellingActor`, `EscalateFromRunningSetsEscalatedWithReason` | `CancelWithoutActorIsAProgrammingError`, `EscalateFailsWhenQueued` | covered |
| A-28 | `RunLimits` value object (3 / 3 / 20 defaults, each >= 1) | `RunLimitsTests.DefaultsAreThreeThreeAndTwenty`, `CreateKeepsCustomValues` | `CreateFailsWhenAnyLimitIsBelowOne` | covered |
| A-29 | Run kinds / statuses are exactly Analyst, Pipeline / the six states | `ReviewFindingKindsTests.RunStatusesAreTheSixSpecifiedStates` **(new)**; `AgentRunLifecycleTests.QueueCreatesQueuedRunWithZeroUsage` | `AgentRunLifecycleTests.QueueThrowsForProgrammingErrors` | covered |
| A-30 | Crash recovery (D3c): `Attempt` starts at 0 and grows on `Start`; `Interrupt` returns Running to Queued while `Attempt < MaxAttempts`, else Failed; recorded stages and loop counters survive | `Runs/AgentRunRecoveryTests.QueuedRunHasAttemptZero`, `StartIncrementsAttempt`, `InterruptReturnsRunToQueuedWhileAttemptsRemain`, `InterruptedRunCanBeStartedAgain`, `InterruptKeepsRecordedStagesAndResumesAtNextStage`, `InterruptKeepsLoopCounters`, `DefaultLimitsAllowThreeAttempts` **(new)** | `InterruptFailsTheRunOnceAttemptsAreUsedUp`, `InterruptFailsWhenQueued`, `IllegalTransitionsFromQueuedAreRejected`, `RunningRunCannotBeStartedAgain` **(new)** | covered |
| A-31 | Consumer decision for a delivery is pure: Ignore / Start / InterruptThenStart / DeadLetter (D7) | `Common/Messaging/AgentRunDeliveryDecisionTests` **(new)** | same file | covered |
| A-32 | LLM ports and agent output contracts are provider-neutral records with validated invariants (D6) | `Agents/Llm/LlmContractTests` **(new)** | same file | covered |

## Domain events (spec list)

| ID | Event | Success (raised with payload) | Failure (not raised) | Status |
|---|---|---|---|---|
| E-01 | `UserCreated` | `UserCreateTests.CreateByActiveAdminBuildsActiveUserAndRaisesUserCreated`, `CreateInitialAdmin...` | `CreateByMemberFails` | covered |
| E-02 | `TaskCreated` | `TaskItemCreateTests.CreateRaisesTaskCreated` | `CreateWithoutTitleFails` | covered |
| E-03 | `TaskStatusChanged` | `TaskItemTransitionTests` / `TaskItemPromoteTests` / `TaskItemEscalateTests` (T-10) | per-method rejection tests assert no events | covered |
| E-04 | `TaskReassigned` | `TaskItemReassignTests.HumanToAgentRecordsReassignmentAndEvent`; `TaskItemReassignDirectionTests.EveryReassignmentIsRecordedAsItsOwnChild` **(new)** | `TaskItemReassignTests.ReassignWithoutContextNoteFails` (`AssertUnchanged` asserts no events) | covered |
| E-05 | `TaskBlocked` (+ `TaskUnblocked`) | `TaskItemBlockingTests.FlagBlockedStoresReasonKeepsAssigneeAndRaisesEvent`, `ClearBlockRemovesBlockAndRaisesEvent` | `FlagBlockedWithoutReasonFails`, `ClearBlockWhenNotBlockedFails` | covered |
| E-06 | `CommentAdded` | `TaskItemCommentTests.AddCommentStoresCommentAndRaisesEvent` | `AddCommentWithoutBodyFails` | covered |
| E-07 | `RefinementRoundEvaluated` | `RefinementRoundTests.EvaluateReadyCopiesProposalIntoConfirmedScoreAndRaisesEvent` | `EvaluateFailsWhileQuestionsAreUnanswered` | covered |
| E-08 | `AgentRunStatusChanged` | `AgentRunStatusEventTests` (A-18) | `AgentRunStatusEventTests.FailedTransitionRaisesNoEvent` | covered |
| E-09 | `TeamCreated`, `ProjectCreated`, `ProjectAccessGranted`, `ProjectAccessRevoked`, `AiProviderConfigChanged` (approved extras) | `TeamTests.CreateValidInputBuildsEmptyTeamAndRaisesTeamCreated`, `ProjectCreateTests.CreateRaisesProjectCreated`, `ProjectAccessTests.GrantAccessAsAdminAddsAccessAndRaisesEvent`, `RevokeAccessAsAdminRemovesAccessAndRaisesEvent`, `AiProviderConfigTests.ConfigureRaisesChangedEvent` | `TeamTests.CreateNameTakenFailsWithoutEvent`, `ProjectAccessTests.GrantAccessAsMemberFails` | covered |

## Approved-design rules (domain-model.md A-1..A-11 and Review cycle 1 rulings) - quick index

| Rule | Where proven |
|---|---|
| A-1 pluralised aggregate folders | G-01 |
| A-2 `bool nameTaken` / `keyTaken` / `emailTaken` in synchronous `Create` | I-03, I-14, P-03 |
| A-3 `TaskNumber`/`BranchName` in Common, `ReserveTaskNumber`, composed key | C-14, P-15, P-16, P-17, G-09 |
| A-4 `Role` in Common, access via `actorTeams`, Admin-only grants, `Project.Create` not Admin-only | C-14, P-04, P-06, P-07, P-10 to P-12 |
| A-5 `ReadyRefinement` / `PromoteToToDo`, Only human confirms, zero-question rounds | C-15, T-03, A-12, A-13 |
| A-6 Assign vs Reassign, first assign no Reassignment, no reassign in Done | T-12 to T-16 |
| A-7 `TaskStatus` per-file alias | compile-time only: every `Tasks/*` test file that names `TaskStatus` uses the alias (a missing alias is CS0104 and breaks the build) |
| A-8 `AiProviderConfigId.Instance`, `GetAsync()` | A-06, C-08 |
| A-9 `ReviewFindingKinds`, global cap 20, Blocked => Escalated, token budget, state machine | A-16 to A-25 |
| A-10 events carry Actor for ActivityEntry mapping | `TaskStatusChanged.ChangedBy` (T-04..T-08), `TaskBlocked.BlockedBy` (T-17), `TaskUnblocked.UnblockedBy` (T-18), `TaskReassigned.By` (T-13), `CommentAdded.Author` (T-20), `RefinementRoundEvaluated.Actor` (A-14), `AgentRunStatusChanged.Actor` (A-18), `AiProviderConfigChanged.Actor` (A-08). Since task 3.4 the activity handlers map each actor to the entry: `Tasks/Activity/ActivityHandlerTests` (one group per handler: type, actor, time, data shape, no sensitive text) and `ActivityHandlerScanTests` (one handler per event, none for agent types) |
| A-11.1 `CreateInitialAdmin` | I-04 |
| A-11.2 last-admin guard on Deactivate | I-07 |
| A-11.3 refresh-token reuse / Deactivate revokes all | I-11 to I-13 |
| A-11.5 decimal `Position` | T-30 |
| A-11.6 blocked tasks cannot move forward | T-11 |
| A-11.7 Escalate only from ToDo/Doing/Review, keeps Score | T-19 |
| A-11.8 Done terminal | T-09 |
| A-11.9 link duplicate = same target + type | T-24 |
| A-11.15 `ReserveTaskNumber` fails on archived | P-16 |
| Review 1: `ReadyRefinement.Create` internal | C-15 |
| Review 1: collections are `AsReadOnly()` | G-04 |
| Review 1: `User` undefined `Role` throws | I-02, I-08 |
| Review 1: `RecordStage` undefined finding bits throw | A-21 |
| Review 1: `Cancel(Actor)`, public `Escalate` | A-27 |
| Review 1: `ConfirmScore(Score, UserId)` without clock | A-13 |
| Review 1: `TaskItem.Move` fails on Done | T-30 |
| Review 1: `AiProviderConfigChanged` carries Actor | A-08 |

## Result

Rules tracked: 131 matrix rows (C 15, G 13, I 16, P 17, T 32, A 29, E 9 - plus the approved-design index which only
points back to those rows). Status: 131 covered, 0 partial, 0 UNCOVERED.

Production gaps / observations (no production code changed, nothing blocked a test):

1. **`ActivityEntry` has no `GetByIdAsync`** on `IActivityEntryRepository` although the brief says every port has
   `GetByIdAsync` + `AddAsync`. The approved design (domain-model.md 3.4) lists only `AddAsync` and `GetByTaskAsync`,
   so `PortConventionTests` encodes the design, not the brief. Informational.
2. **Task display key** ("TP-42") has no domain API: it is composed on read from `ProjectKey` + `TaskNumber` (A-3).
   Only the building blocks and their composition can be tested (P-17). Informational.
3. **Rules the domain cannot enforce** (by design, left to the application and recorded as `// DECISION`):
   "only when no users exist" for `CreateInitialAdmin`, a new refinement round while the previous is Open, answer
   comments belonging to the task, link targets in the same project / dependency cycles, and `TaskBlocked` actually
   stopping agent work (the event is raised; the handler is out of scope). No test can exist for them in this project.
4. `UnitOfWorkTests` only proves the contract compiles (default `CancellationToken`); the shape is now also pinned by
   `PortConventionTests.UnitOfWorkLivesInCommonPrimitives`.

## Mutation sanity check

Six one-line mutations of production code were applied locally, the suite run, and the file restored with
`git checkout -- <file>` (tree verified clean afterwards). All were killed:

| Mutation | Failing test(s) |
|---|---|
| `Deactivate` last-admin guard `<= 1` -> `< 1` | `UserLifecycleTests.DeactivateLastAdminFailsAndStaysActive`, `ChangeRoleDemotingLastAdminFailsAndKeepsRole`, `DeactivateFailureLeavesTokensUntouched` |
| `StartDoing` assignee guard disabled | `TaskItemTransitionTests.StartDoingWithoutAssigneeFails` |
| `Complete` blocked guard disabled | `TaskItemTransitionTests.CompleteWhileBlockedFailsAndLeavesResolvedAtEmpty` |
| global stage cap `>=` -> `>` | `AgentRunPipelineTests.GlobalStageCapEscalatesWhenPipelineIsStillIncomplete`, `DefaultGlobalCapIsTwentyStageExecutions` |
| `ReserveTaskNumber` archived guard disabled | `ProjectTaskNumberTests.ReserveOnArchivedProjectFailsAndKeepsCounter` |
| reviewer design bounce restarts at Implementer instead of Architect | `AgentRunPipelineTests.ReviewerBounceWithDesignFindingRestartsAtArchitect`, `ReviewerBounceWithPatternFindingRestartsAtArchitect`, `CycleNumbersGrowPerStageKind` |
