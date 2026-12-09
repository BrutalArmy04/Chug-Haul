using UnityEngine;

public class IndustryWorkAnimation : MonoBehaviour
{
    [SerializeField] private Animator[] animators;
    [SerializeField] private ParticleSystem[] particles;
    [SerializeField] private bool startWorking = true;

    public bool IsWorking { get; private set; }

    // Set once Play or Stop has been called. In the game, ProductionFeedback calls them as soon
    // as the building appears, and Start must not override that (e.g. a factory that stalled
    // before its first frame). On its own, in a test scene, Start still applies startWorking.
    private bool told;

    private void Start()
    {
        if (told) return;
        if (startWorking) Play();
        else Stop();
    }

    [ContextMenu("Play")]
    public void Play()
    {
        told = true;
        IsWorking = true;
        foreach (var a in animators)
            if (a != null) a.speed = 1f;
        foreach (var p in particles)
            if (p != null && !p.isPlaying) p.Play();
    }

    [ContextMenu("Stop")]
    public void Stop()
    {
        told = true;
        IsWorking = false;
        foreach (var a in animators)
            if (a != null) a.speed = 0f;
        foreach (var p in particles)
            if (p != null) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}