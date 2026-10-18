using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Godot;

internal static class GameSessionTestFactory
{
    private static long _borrowerSerial;

    internal static GameSession CreateBorrowingProcessSnapshot()
    {
        return Engine.GetMainLoop() is SceneTree tree
            ? CreateBorrowingProcessSnapshot(tree)
            : throw new InvalidOperationException(
                "A running SceneTree is required to borrow process content."
            );
    }

    internal static GameSession CreateBorrowingProcessSnapshot(string nodeName)
    {
        GameSession session = CreateBorrowingProcessSnapshot();
        session.Name = nodeName ?? string.Empty;
        return session;
    }

    internal static GameSession CreateForCoordinatorAttachment(string nodeName = "GameSession")
    {
        return new GameSession { Name = nodeName ?? "GameSession" };
    }

    internal static GameSession CreateForCoordinatorAttachment(
        GameSessionPersistenceOptions persistenceOptions,
        string nodeName = "GameSession"
    )
    {
        ArgumentNullException.ThrowIfNull(persistenceOptions);
        return new GameSession(persistenceOptions) { Name = nodeName ?? "GameSession" };
    }

    internal static GameSession CreateBorrowingProcessSnapshot(
        SceneTree tree,
        GameSessionPersistenceOptions persistenceOptions = null
    )
    {
        ArgumentNullException.ThrowIfNull(tree);
        ApplicationLifetimeCoordinator coordinator = tree.Root.GetNode<ApplicationLifetimeCoordinator>(
            "ApplicationLifetimeCoordinator"
        );
        ProcessContentHost host = coordinator.ContentHost;
        ContentSnapshot snapshot = host.GetSnapshot();
        var session = new GameSession(
            persistenceOptions ?? GameSessionPersistenceOptions.Production
        );
        string borrowerId =
            $"content-snapshot:test-session:{Interlocked.Increment(ref _borrowerSerial)}";
        host.RegisterSnapshotBorrower(borrowerId, session);
        try
        {
            session.BindContent(snapshot);
            session.BindContentBorrower(host, borrowerId);
            return session;
        }
        catch
        {
            host.UnregisterSnapshotBorrower(borrowerId);
            session.Dispose();
            throw;
        }
    }

    internal static GameSessionPersistenceOptions CreateAbsoluteTempPersistenceOptions(
        string testName,
        out string ownedDirectory
    )
    {
        ValidateTempTestName(testName);
        string root = Path.GetFullPath(
            Path.Combine(Path.GetTempPath(), "magic-equipment-tests")
        );
        Directory.CreateDirectory(root);
        ownedDirectory = Path.GetFullPath(
            Path.Combine(root, $"{testName}-{Guid.NewGuid():N}")
        );
        if (!string.Equals(Path.GetDirectoryName(ownedDirectory), root, StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Temporary persistence directory escaped its owned root.");
        Directory.CreateDirectory(ownedDirectory);
        return new GameSessionPersistenceOptions(
            ownedDirectory,
            Path.Combine(ownedDirectory, "index.dat")
        );
    }

    internal static void DeleteAbsoluteTempPersistenceDirectory(
        string testName,
        string ownedDirectory
    )
    {
        if (string.IsNullOrWhiteSpace(ownedDirectory))
            return;
        ValidateTempTestName(testName);
        string root = Path.GetFullPath(
            Path.Combine(Path.GetTempPath(), "magic-equipment-tests")
        );
        string resolved = Path.GetFullPath(ownedDirectory);
        string leaf = Path.GetFileName(resolved);
        string prefix = $"{testName}-";
        bool owned = string.Equals(
                Path.GetDirectoryName(resolved),
                root,
                StringComparison.OrdinalIgnoreCase
            )
            && leaf.StartsWith(prefix, StringComparison.Ordinal)
            && Guid.TryParseExact(leaf[prefix.Length..], "N", out _);
        if (!owned)
            throw new InvalidOperationException("Refusing to delete an unowned persistence directory.");
        if (Directory.Exists(resolved))
            Directory.Delete(resolved, recursive: true);
    }

    private static void ValidateTempTestName(string testName)
    {
        if (
            string.IsNullOrWhiteSpace(testName)
            || testName.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0
            || testName.Contains(Path.DirectorySeparatorChar)
            || testName.Contains(Path.AltDirectorySeparatorChar)
        )
        {
            throw new ArgumentException("Invalid temporary persistence test name.", nameof(testName));
        }
    }

    internal static ContentSnapshot GetProcessSnapshot()
    {
        return Engine.GetMainLoop() is SceneTree tree
            ? tree.Root
                .GetNode<ApplicationLifetimeCoordinator>("ApplicationLifetimeCoordinator")
                .ContentHost.GetSnapshot()
            : throw new InvalidOperationException(
                "A running SceneTree is required to read process content."
            );
    }

    internal static GameSession CreateSyntheticFromProcessSnapshot(
        Action<SyntheticContentSnapshotSeed> configure
    )
    {
        SyntheticContentSnapshotSeed seed = SyntheticContentSnapshotFactory.CreateSeed(
            GetProcessSnapshot()
        );
        configure?.Invoke(seed);
        return CreateSynthetic(SyntheticContentSnapshotFactory.Create(seed));
    }

    internal static GameSession CreateSynthetic(ContentSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        var session = new GameSession();
        try
        {
            session.BindContent(snapshot);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

    internal static GameSession CreateSynthetic(
        HeadlessGameTestSession headlessSession,
        Action<SyntheticContentSnapshotSeed> configure
    )
    {
        ArgumentNullException.ThrowIfNull(headlessSession);
        GameSession session = CreateSyntheticFromProcessSnapshot(
            configure
        );
        try
        {
            headlessSession.BindOwnedGameSessionForTests(session);
            return session;
        }
        catch
        {
            session.Dispose();
            throw;
        }
    }

}
