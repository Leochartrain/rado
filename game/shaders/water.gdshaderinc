// Light and haze inside the sea, shared by everything that lives in it.
// The engine fog (Main.World.cs, SeaColor) uses the same colours for ordinary materials.
global uniform float sea_under;     // 1 when the camera is below the surface
global uniform float sea_cam_depth; // metres, 0 above
global uniform vec3 sea_glow;       // daylight entering the water
global uniform vec4 sea_haze;       // above the surface: colour, density

const float SEA_DENSITY = 0.030;
const vec3 SEA_ABSORB = vec3(0.100, 0.042, 0.026);

// Blue seen in a direction: turquoise near the surface, darker with depth and when looking down.
vec3 sea_color(float up) {
	float d = max(sea_cam_depth - up * 20.0, 0.0);
	return sea_glow * vec3(0.05, 0.46, 0.56) * exp(-vec3(0.150, 0.056, 0.036) * d);
}

// Daylight left at this height, compared to the camera (the sun itself is dimmed on the CPU).
vec3 sea_light(float y) {
	return min(exp(-SEA_ABSORB * (max(-y, 0.0) - sea_cam_depth)), vec3(1.6));
}

vec4 sea_fog(vec3 to_point) {
	float dist = length(to_point);
	if (sea_under > 0.5) return vec4(sea_color(to_point.y / dist), 1.0 - exp(-dist * SEA_DENSITY));
	return vec4(sea_haze.rgb, 1.0 - exp(-dist * sea_haze.a));
}

// Light focused by the waves: two sheared noises whose ridges cross. Fades with depth.
float sea_caustics(sampler2D noise, vec3 p, float t) {
	float a = textureLod(noise, p.xz * 0.060 + vec2(t * 0.020, 0.0) + p.y * 0.02, 0.0).r;
	float b = textureLod(noise, p.zx * 0.071 - vec2(0.0, t * 0.017) + p.y * 0.02, 0.0).r;
	return clamp(pow(max(1.0 - abs(a - b) * 2.6, 0.0), 9.0), 0.0, 1.0) * exp(p.y * 0.055);
}
