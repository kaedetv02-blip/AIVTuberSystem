using System.Collections;
using System.Reflection;
using NUnit.Framework;
using UnityEngine;
using UnityEngine.TestTools;

public sealed class IceSurvivalPlayModeTests
{
    private GameObject root, first, second;
    private IceSurvivalManager board;
    private static void Set(object target, string field, object value) =>
        target.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(target, value);

    [SetUp]
    public void SetUp()
    {
        root = new GameObject("Test Arena");
        board = root.AddComponent<IceSurvivalManager>();
        first = Player("Kuroe", new Vector3(-0.7f, 1f, 0f));
        second = Player("Ruru", new Vector3(0.7f, 1f, 0f));
        Set(board, "layerCount", 2);
        Set(board, "layerHeight", 3.2f);
        Set(board, "arenaRadius", 1.7f);
        Set(board, "character1", first.transform);
        Set(board, "character2", second.transform);
        Set(board, "countdownSeconds", 0.05f);
        Set(board, "collapseInterval", 30f);
    }

    [UnityTearDown]
    public IEnumerator TearDown()
    {
        Object.Destroy(root); Object.Destroy(first); Object.Destroy(second);
        yield return null;
    }

    [UnityTest]
    public IEnumerator BuildsLayeredArenaAndResetClearsIt()
    {
        board.StartGame();
        yield return null;
        Assert.That(board.TotalTileCount, Is.GreaterThan(2));
        Assert.That(board.State, Is.EqualTo(IceRoundState.Countdown).Or.EqualTo(IceRoundState.Playing));
        Assert.That(first.transform.position.y, Is.GreaterThan(3f));
        board.StopAndResetGame();
        Assert.That(board.IsRunning, Is.False);
        Assert.That(board.State, Is.EqualTo(IceRoundState.Idle));
        yield return null;
        Assert.That(board.TotalTileCount, Is.Zero);
    }

    [Test]
    public void ExplosionImpulseAlwaysPointsIntoArenaAndIsCapped()
    {
        Vector3 velocity = IceSurvivalManager.CalculateContainedBlastVelocity(new Vector3(7f, 5f, 0f), Vector3.zero);
        Assert.That(velocity.x, Is.LessThan(0f));
        Assert.That(new Vector2(velocity.x, velocity.z).magnitude, Is.EqualTo(1.8f).Within(0.001f));
        Assert.That(velocity.y, Is.EqualTo(2.4f).Within(0.001f));
    }

    [Test]
    public void ExplosionAtCenterHasNoHorizontalLaunch()
    {
        Vector3 velocity = IceSurvivalManager.CalculateContainedBlastVelocity(Vector3.up, Vector3.zero);
        Assert.That(velocity.x, Is.Zero);
        Assert.That(velocity.z, Is.Zero);
        Assert.That(velocity.y, Is.EqualTo(2.4f).Within(0.001f));
    }

    [UnityTest]
    public IEnumerator BombVfxCanConfigureParticlesWithoutRuntimeErrors()
    {
        board.StartGame();
        yield return new WaitForSeconds(0.1f);
        board.TriggerBombInterference(0, "Test Viewer");
        yield return new WaitForSeconds(1.35f);
        Assert.That(Object.FindFirstObjectByType<ParticleSystem>(), Is.Not.Null);
    }

    private static GameObject Player(string name, Vector3 position)
    {
        GameObject player = new GameObject(name);
        player.transform.position = position;
        Rigidbody body = player.AddComponent<Rigidbody>();
        body.isKinematic = true;
        player.AddComponent<CapsuleCollider>();
        return player;
    }
}
