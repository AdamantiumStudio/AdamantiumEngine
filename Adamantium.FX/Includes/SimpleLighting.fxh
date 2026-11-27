// The simple lighting model: diffuse light and a Blinn-Phong highlight from the surface's color alone - cheap, and needing
// nothing prepared. In a linear frame it is lit in linear light, as the PBR model is; in a frame the screen shows, in
// sRGB as it always was.

struct BlinnPhong : ILightResponse
{
    float3 surface;
    float3 n;
    float3 toEye;

    float3 Respond(float3 toLight, float3 radiance)
    {
        float diffuse = saturate(dot(n, toLight));
        float specular = diffuse > 0.0f ? pow(saturate(dot(n, normalize(toLight + toEye))), 32.0f) * 0.25f : 0.0f;
        return (surface * diffuse + specular) * radiance;
    }
};

// A simple surface's color, given in linear light, as it is lit: as it is for a linear frame, in sRGB for one the screen
// shows.
float3 SimpleSurface(float3 color)
{
    return LinearFrame != 0 ? color : Srgb(color);
}

// A simple surface, its color in linear light, lit at a position in view space by the ambient light and every light that
// reaches it.
float3 Shade(float3 surface, float3 position, float3 normal, float2 pixel)
{
    float3 toEye = normalize(-position);
    BlinnPhong response;
    response.surface = SimpleSurface(surface);
    response.toEye = toEye;
    response.n = FacingNormal(normal, toEye);
    return response.surface * Ambient + DirectLight(response, position, response.n, pixel);
}
