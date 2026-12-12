using System.Reflection;
using FluentAssertions;
using NetArchTest.Rules;
using VariableCompensation.Application.Abstractions.Persistence;
using VariableCompensation.Application.Evaluation.Models;
using VariableCompensation.Application.Evaluation.Queries;
using VariableCompensation.Domain.Entities.Evaluation;
using VariableCompensation.Infrastructure.Persistence;

namespace VariableCompensation.Architecture.Tests;

/// <summary>
/// The history of evaluations is there to be looked at. Nothing may be calculated, listed or decided from it, so
/// these tests name everything that touches it. A new name here needs that reason, not just a passing test.
/// </summary>
[Trait("Category", "Architecture")]
public class EvaluationHistoryTests
{
    private static readonly Assembly[] Assemblies =
    [
        typeof(Domain.ErrorCodes).Assembly,
        typeof(Application.DependencyInjection).Assembly,
        typeof(AppDbContext).Assembly,
        typeof(Api.DependencyInjection).Assembly,
    ];

    [Fact]
    public void Snapshots_AreReachedOnlyByTheRecorderTheReaderAndTheHistoryQuery()
    {
        var users = Types.InAssemblies(Assemblies)
            .That()
            .HaveDependencyOnAny(
                typeof(EvaluationSnapshot).FullName,
                typeof(IEvaluationSnapshotReader).FullName,
                typeof(SavedEvaluationSnapshot).FullName)
            .And()
            .DoNotResideInNamespace("VariableCompensation.Infrastructure.Migrations")
            .GetTypes()
            .Select(type => (type.DeclaringType ?? type).Name)
            .Distinct();

        users.Should().BeEquivalentTo(
            "EvaluationSnapshotConfiguration",
            "EvaluationSnapshotRecorder",
            nameof(IEvaluationSnapshotReader),
            nameof(SavedEvaluationSnapshot),
            "EvaluationSnapshotReader",
            "AuthDependencyInjection",
            nameof(GetEvaluationSnapshotsQueryHandler));
    }

    [Fact]
    public void WhatTheHistoryShows_IsReadOnlyByTheHistoryEndpoint()
    {
        var users = Types.InAssemblies(Assemblies)
            .That()
            .HaveDependencyOnAny(
                typeof(GetEvaluationSnapshotsQuery).FullName,
                typeof(EvaluationHistoryResponse).FullName,
                typeof(EvaluationSnapshotResponse).FullName)
            .GetTypes()
            .Select(type => (type.DeclaringType ?? type).Name)
            .Distinct();

        users.Should().BeEquivalentTo(
            nameof(EvaluationHistoryResponse),
            nameof(GetEvaluationSnapshotsQuery),
            nameof(GetEvaluationSnapshotsQueryHandler),
            "EvaluationsController");
    }

    [Fact]
    public void Evaluation_HasNoWayToItsSnapshots()
    {
        typeof(Evaluation).GetProperties()
            .SelectMany(property => property.PropertyType.GetGenericArguments().Append(property.PropertyType))
            .Should().NotContain(typeof(EvaluationSnapshot));
        typeof(AppDbContext).GetProperties()
            .SelectMany(property => property.PropertyType.GetGenericArguments())
            .Should().NotContain(typeof(EvaluationSnapshot));
    }
}
