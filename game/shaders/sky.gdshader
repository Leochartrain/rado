shader_type sky;
// Rado sky: gradient, sun or moon, two cloud decks lit from the sun side, stars.
#include "water.gdshaderinc"
uniform vec3 top_color : source_color;
uniform vec3 horizon_color : source_color;
uniform vec3 cloud_light : source_color;
uniform vec3 cloud_dark : source_color;
uniform float night = 0.0;
uniform float cover = 0.5;
uniform vec2 shift = vec2(0.0);
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;

float hash(vec3 p) { return fract(sin(dot(p, vec3(127.1, 311.7, 74.7))) * 43758.5453); }

float clouds(vec2 uv) {
	float base = textureLod(noise, uv * 0.055 + shift, 0.0).r;
	float mid = textureLod(noise, uv * 0.17 + shift * 2.1, 0.0).r;
	float fine = textureLod(noise, uv * 0.55 + shift * 3.7, 0.0).r;
	return base * 0.58 + mid * 0.29 + fine * 0.13;
}

void sky() {
	vec3 d = EYEDIR;
	float up = max(d.y, 0.0);
	vec3 col = mix(horizon_color, top_color, 1.0 - pow(1.0 - up, 4.0));
	float s = max(dot(d, LIGHT0_DIRECTION), 0.0);
	vec3 light = LIGHT0_COLOR * LIGHT0_ENERGY;
	float haze = pow(1.0 - up, 6.0);
	col += light * (pow(s, 6.0) * 0.10 * haze + pow(s, 90.0) * 0.16) * mix(1.0, 0.35, night);

	float veil = 0.0;
	if (d.y > 0.015) {
		vec2 uv = d.xz / (d.y + 0.09);
		float n = clouds(uv);
		float edge = 1.0 - cover;
		float a = smoothstep(edge, edge + 0.20, n);
		// Thickness toward the light gives a bright rim and a grey belly.
		float n2 = clouds(uv + LIGHT0_DIRECTION.xz * 0.55);
		float lit = clamp(0.55 + (n - n2) * 4.5, 0.0, 1.0);
		vec3 c = mix(cloud_dark, cloud_light, lit);
		c += light * pow(s, 14.0) * 0.55 * (1.0 - a * 0.7);
		veil = a * smoothstep(0.015, 0.16, d.y);
		col = mix(col, c, veil * 0.92);
		if (night > 0.01 && !AT_CUBEMAP_PASS) {
			vec3 g = d * 170.0;
			float h = hash(floor(g));
			float star = step(0.9965, h) * smoothstep(0.45, 0.05, length(fract(g) - 0.5));
			col += vec3(0.75, 0.85, 1.0) * star * (0.35 + 0.65 * fract(h * 917.0)) * night * (1.0 - veil) * smoothstep(0.02, 0.25, d.y);
		}
	}
	if (!AT_CUBEMAP_PASS) {
		float disc = smoothstep(0.99985, 0.99993, s) * (1.0 - night) + smoothstep(0.99968, 0.99974, s) * night;
		col += mix(light * 14.0, vec3(0.75, 0.80, 0.85), night) * disc * (1.0 - veil * 0.9) * (1.0 - smoothstep(0.75, 0.95, cover));
	}
	COLOR = d.y < 0.0 ? mix(horizon_color, horizon_color * 0.35, smoothstep(0.0, -0.2, d.y)) : col;
	if (sea_under > 0.5) COLOR = sea_color(d.y);
}
