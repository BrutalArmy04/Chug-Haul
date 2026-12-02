using UnityEngine;

public class IndustryWorkAnimation : MonoBehaviour
{
    [SerializeField] private Animator[] animators;
    [SerializeField] private ParticleSystem[] particles;
    [SerializeField] private bool startWorking = true;

    public bool IsWorking { get; private set; }

    private void Start()
    {
        if (startWorking) Play();
        else Stop();
    }

    [ContextMenu("Play")]
    public void Play()
    {
        IsWorking = true;
        foreach (var a in animators)
            if (a != null) a.speed = 1f;
        foreach (var p in particles)
            if (p != null && !p.isPlaying) p.Play();
    }

    [ContextMenu("Stop")]
    public void Stop()
    {
        IsWorking = false;
        foreach (var a in animators)
            if (a != null) a.speed = 0f;
        foreach (var p in particles)
            if (p != null) p.Stop(true, ParticleSystemStopBehavior.StopEmitting);
    }
}