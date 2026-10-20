# ADR 0019: Refinement round lifecycle and promotion

## Status

Accepted

## Date

2026-10-20

## Context

The Analyst agent asks questions in rounds until a task is ready; a ready task must reach ToDo with a confirmed score.

## Decision

A round is Open, then evaluated once as Ready or NeedsAnotherRound (final). The next attempt is a new round, at most `DefaultMaxRounds = 3`. After Ready a human may overwrite the score with `ConfirmScore`. `ToReadyRefinement()` is the only way to obtain the `ReadyRefinement` proof, and `PromoteToToDo` is the only Backlog -> ToDo path.

## Options considered

- Mutate a single round across attempts: rejected, loses the history of questions and scores.
- Let `PromoteToToDo` take a raw score: rejected, allows skipping refinement.

## Consequences

After max rounds the task stays in Backlog and a human decides. Sequence in `refinement-round.md`.
