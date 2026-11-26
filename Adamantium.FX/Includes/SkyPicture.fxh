// A picture of the whole sky, laid out round the vertical: across, round it; down, from straight up. Up is -Y.

static const float Pi = 3.14159265f;

// Where a direction falls on a picture of the whole sky.
float2 SkyPlaceOf(float3 direction)
{
    return float2(atan2(direction.z, direction.x) / (2.0f * Pi) + 0.5f, acos(clamp(-direction.y, -1.0f, 1.0f)) / Pi);
}

float3 SkyDirectionOf(float2 place)
{
    float around = (place.x - 0.5f) * 2.0f * Pi;
    float down = place.y * Pi;
    return float3(cos(around) * sin(down), -cos(down), sin(around) * sin(down));
}
