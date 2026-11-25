using System;
using System.Collections.Generic;
using System.IO;

public partial class run_content_json_transactional_publish_scenario_regression
    : LifecycleTestSceneTree
{
    private const string TemporaryRootName = "magic-content-json-publisher-tests";
    private readonly TestHarness _test = new();

    public override void _Initialize()
    {
        RunAfterProcessStartup(Run);
    }

    private void Run()
    {
        try
        {
            TestReplacementPublishesExactNewGenerationWithCanonicalLineEndings();
            TestPromotionFailureRestoresPreviousGeneration();
            TestPreflightRejectionLeavesExistingGenerationUntouched();
        }
        catch (Exception exception)
        {
            _test.Fail($"Content JSON transactional publish scenario: {exception}");
        }
        finally
        {
            RequestTestExit(_test.Finish("Content JSON transactional publish scenario regression"));
        }
    }

    private void TestReplacementPublishesExactNewGenerationWithCanonicalLineEndings()
    {
        string root = CreateOwnedRoot();
        string target = Path.Combine(root, "skills");
        try
        {
            var publisher = new ContentJsonTransactionalDirectoryPublisher();
            publisher.Publish(target, Files("{\"generation\":1}\r\n", "{\"entry\":\"old\"}\r"));
            publisher.Publish(target, Files("{\"generation\":2}", "{\"entry\":\"new\"}"));

            _test.Eq(File.ReadAllText(Path.Combine(target, "manifest.json")), "{\"generation\":2}\n",
                "正式 replacement 应发布新 manifest，并规范化为单个 LF 结尾。 ");
            _test.Eq(File.ReadAllText(Path.Combine(target, "entries.json")), "{\"entry\":\"new\"}\n",
                "正式 replacement 应发布同一 generation 的 entries。 ");
            _test.False(File.Exists(Path.Combine(root, ".skills.publish.lock")),
                "成功 publication 后不应遗留 publication lock。 ");
            _test.False(HasTransactionArtifact(root, "skills"),
                "成功 replacement 后不应遗留 staging 或 backup generation。 ");
        }
        finally
        {
            DeleteOwnedRoot(root);
        }
    }

    private void TestPromotionFailureRestoresPreviousGeneration()
    {
        string root = CreateOwnedRoot();
        string target = Path.Combine(root, "skills");
        try
        {
            var initialPublisher = new ContentJsonTransactionalDirectoryPublisher();
            initialPublisher.Publish(target, Files("{\"generation\":1}", "{\"entry\":\"old\"}"));

            var failingPublisher = new ContentJsonTransactionalDirectoryPublisher(
                beforeMoveForTests: (phase, _, _) =>
                {
                    if (phase == ContentJsonDirectoryMovePhase.StagingToTarget)
                        throw new IOException("simulated promotion failure");
                }
            );
            ExpectIOException(
                () => failingPublisher.Publish(target, Files("{\"generation\":2}", "{\"entry\":\"new\"}")),
                "simulated promotion failure",
                "staging-to-target move failure 应向调用方可见。"
            );

            _test.Eq(File.ReadAllText(Path.Combine(target, "manifest.json")), "{\"generation\":1}\n",
                "promotion 失败后应恢复原 manifest，而不是半发布的新 generation。 ");
            _test.Eq(File.ReadAllText(Path.Combine(target, "entries.json")), "{\"entry\":\"old\"}\n",
                "promotion 失败后应恢复原 entries。 ");
            _test.False(File.Exists(Path.Combine(root, ".skills.publish.lock")),
                "失败且 rollback 成功后不应遗留 publication lock。 ");
            _test.False(HasTransactionArtifact(root, "skills"),
                "失败且 rollback 成功后不应遗留 staging 或 backup artifact。 ");
        }
        finally
        {
            DeleteOwnedRoot(root);
        }
    }

    private void TestPreflightRejectionLeavesExistingGenerationUntouched()
    {
        string root = CreateOwnedRoot();
        string target = Path.Combine(root, "skills");
        try
        {
            var publisher = new ContentJsonTransactionalDirectoryPublisher();
            publisher.Publish(target, Files("{\"generation\":1}", "{\"entry\":\"old\"}"));

            ExpectArgumentException(
                () => publisher.Publish(
                    target,
                    new[]
                    {
                        new ContentJsonOutputFile("manifest.json", "{\"generation\":2}"),
                        new ContentJsonOutputFile("manifest.json", "{\"entry\":\"duplicate\"}"),
                    }
                ),
                "Duplicate content JSON output file",
                "duplicate generated file names 必须在 publication 前被拒绝。"
            );

            _test.Eq(File.ReadAllText(Path.Combine(target, "manifest.json")), "{\"generation\":1}\n",
                "preflight 拒绝不能改写已发布 manifest。 ");
            _test.Eq(File.ReadAllText(Path.Combine(target, "entries.json")), "{\"entry\":\"old\"}\n",
                "preflight 拒绝不能删除同 generation 的其他文件。 ");
            _test.False(File.Exists(Path.Combine(root, ".skills.publish.lock")),
                "preflight 拒绝不应创建 publication lock。 ");
        }
        finally
        {
            DeleteOwnedRoot(root);
        }
    }

    private static IReadOnlyList<ContentJsonOutputFile> Files(string manifest, string entries)
    {
        return new[]
        {
            new ContentJsonOutputFile("manifest.json", manifest),
            new ContentJsonOutputFile("entries.json", entries),
        };
    }

    private void ExpectIOException(Action action, string requiredFragment, string message)
    {
        try
        {
            action();
            _test.Fail(message);
        }
        catch (IOException exception)
        {
            _test.True(exception.Message.Contains(requiredFragment, StringComparison.Ordinal),
                $"{message} actual={exception.Message}");
        }
    }

    private void ExpectArgumentException(Action action, string requiredFragment, string message)
    {
        try
        {
            action();
            _test.Fail(message);
        }
        catch (ArgumentException exception)
        {
            _test.True(exception.Message.Contains(requiredFragment, StringComparison.Ordinal),
                $"{message} actual={exception.Message}");
        }
    }

    private static bool HasTransactionArtifact(string root, string targetName)
    {
        return Directory.GetFileSystemEntries(root, $".{targetName}.staging-*").Length > 0
            || Directory.GetFileSystemEntries(root, $".{targetName}.backup-*").Length > 0;
    }

    private static string CreateOwnedRoot()
    {
        string parent = Path.Combine(Path.GetTempPath(), TemporaryRootName);
        Directory.CreateDirectory(parent);
        string root = Path.Combine(parent, Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        return root;
    }

    private static void DeleteOwnedRoot(string root)
    {
        if (string.IsNullOrWhiteSpace(root))
            return;
        string parent = Path.GetFullPath(Path.Combine(Path.GetTempPath(), TemporaryRootName));
        string resolved = Path.GetFullPath(root);
        if (!string.Equals(Path.GetDirectoryName(resolved), parent, StringComparison.OrdinalIgnoreCase)
            || !Guid.TryParseExact(Path.GetFileName(resolved), "N", out _))
        {
            throw new InvalidOperationException("Refusing to delete an unowned content publisher test directory.");
        }
        if (Directory.Exists(resolved))
            Directory.Delete(resolved, recursive: true);
    }
}
