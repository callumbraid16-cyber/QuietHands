// How bright each nearby lamp is right now, so that baked light can flicker and fail along with them.
#ifndef QH_LAMP_LEVELS
#define QH_LAMP_LEVELS
#define QH_LAMPS 12
float4 _QHLamps[QH_LAMPS];       // Place, and how bright it is now compared with when the light was baked.
float4 _QHLampColours[QH_LAMPS]; // Colour times power, and power on its own.
float _QHLampCount;
float _QHLampAverage;

half LampLevel(float3 p)
{
    if (_QHLampCount < 1) return 1;
    float sum = .0001, lit = .0001 * _QHLampAverage;
    for (int i = 0; i < (int)_QHLampCount; i++)
    {
        float3 d = p - _QHLamps[i].xyz;
        float w = _QHLampColours[i].w / (1 + dot(d, d));
        w *= w;
        sum += w;
        lit += w * _QHLamps[i].w;
    }
    return lit / sum;
}
#endif
