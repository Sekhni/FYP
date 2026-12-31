using UnityEngine;

/// <summary>
/// Makes a torch light flicker by moving its brightness up and down smoothly
/// (Perlin noise) around the value set on the Light. Only for looks.
/// </summary>
[RequireComponent(typeof(Light))]
public class TorchFlicker : MonoBehaviour
{
    [Tooltip("How far the brightness moves, as a share of the light's own intensity.")]
    [SerializeField, Range(0f, 1f)] private float amount = 0.2f;
    [Tooltip("How fast it flickers.")]
    [SerializeField] private float speed = 4f;

    private Light torch;
    private float baseIntensity;
    private float seed;   // a different place in the noise, so torches don't flicker together

    private void Awake()
    {
        torch = GetComponent<Light>();
        baseIntensity = torch.intensity;
        seed = Random.value * 100f;
    }

    private void Update()
    {
        float noise = Mathf.PerlinNoise(seed, Time.time * speed) * 2f - 1f;   // about -1 to 1
        torch.intensity = baseIntensity * (1f + amount * noise);
    }
}
