shader_type spatial;
// Ground of the island. The mesh is sampled from Island.HeightAt, so there is no second copy of the formula (ADR 0010).
// COLOR.r: how much jungle soil. COLOR.g: trodden ground of the camp.
#include "water.gdshaderinc"
uniform sampler2D sand_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D sand_nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D wet_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D leaves_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D leaves_nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D soil_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float time = 0.0;
uniform vec3 sand_tone = vec3(1.0); // white coral, black ash
uniform vec3 rock_tone = vec3(1.0);
varying vec3 wpos;
varying vec3 own; // before the curve of the Earth lowers it
varying vec3 wn;

void vertex() {
	own = VERTEX;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = NORMAL;
	TANGENT = vec3(1.0, 0.0, 0.0);
	BINORMAL = vec3(0.0, 0.0, 1.0);
}

// Sand, jungle and rock seldom meet: each is only read where it shows. Slopes are taken first, as branches lose them.
vec4 look(sampler2D t, vec2 p, vec2 dx, vec2 dy, float k) { return textureGrad(t, p * k, dx * k, dy * k); }

void fragment() {
	vec2 p = wpos.xz, dx = dFdx(p), dy = dFdy(p);
	float grain = texture(noise, p * 0.09).r;
	float broad = texture(noise, p * 0.023).r;
	float jungle = smoothstep(0.30, 0.70, COLOR.r + (grain - 0.5) * 0.7);
	float trodden = smoothstep(0.2, 0.7, COLOR.g + (grain - 0.5) * 0.4);
	float rock = smoothstep(0.17, 0.30, 1.0 - wn.y + (grain - 0.5) * 0.12) * smoothstep(0.8, 2.0, own.y);
	float under = smoothstep(0.0, -1.2, own.y);
	// The last wave leaves the sand dark and shiny.
	float wet = (1.0 - smoothstep(0.10, 0.34, own.y + (grain - 0.5) * 0.10)) * smoothstep(-1.6, -0.2, own.y);
	vec3 c = vec3(0.0), sand = vec3(0.0), bumps = vec3(0.5, 0.5, 1.0);
	if (rock < 1.0) {
		if (jungle < 1.0 || trodden > 0.0) {
			float l = dot(look(sand_diff, p, dx, dy, 0.23).rgb, vec3(0.4));
			sand = mix(vec3(0.60, 0.50, 0.35), vec3(0.90, 0.80, 0.60), clamp(l * 2.1, 0.0, 1.0)) * (0.88 + 0.22 * broad) * sand_tone;
			if (wet > 0.0) sand = mix(sand, sand * vec3(0.52, 0.49, 0.46) + look(wet_diff, p, dx, dy, 0.2).rgb * 0.10, wet);
			if (under > 0.0) {
				// Down in the lagoon: ripples, then the colour of the open sea floor.
				float ripple = 0.5 + 0.5 * sin(p.x * 2.6 + p.y * 1.1 + broad * 14.0);
				sand = mix(sand, vec3(0.90, 0.83, 0.65) * (0.70 + 0.16 * ripple + l * 0.25) * mix(vec3(1.0), sand_tone, 0.7), under);
			}
			bumps = look(sand_nor, p, dx, dy, 0.23).xyz;
			c = sand;
		}
		if (jungle > 0.0) {
			vec3 leaves = look(leaves_diff, p, dx, dy, 0.31).rgb;
			// Moss and short grass keep the grain of the litter, in greens.
			float blades = dot(leaves, vec3(0.4)) + dot(look(leaves_diff, p.yx, dx.yx, dy.yx, 1.3).rgb, vec3(0.25));
			vec3 grass = mix(vec3(0.045, 0.080, 0.018), vec3(0.20, 0.27, 0.075), clamp(blades * 1.5 - 0.12, 0.0, 1.0)) * (0.75 + 0.5 * grain);
			c = mix(c, mix(leaves * vec3(0.52, 0.62, 0.34), grass, smoothstep(0.42, 0.62, broad)), jungle);
			bumps = mix(bumps, look(leaves_nor, p, dx, dy, 0.31).xyz, jungle);
		}
		if (trodden > 0.0) c = mix(c, mix(sand, look(soil_diff, p, dx, dy, 0.35).rgb * vec3(1.15, 1.0, 0.8), 0.55), trodden);
	}
	if (rock > 0.0) {
		vec2 q = p + wpos.y * 0.68, qx = dx + dFdx(wpos.y) * 0.68, qy = dy + dFdy(wpos.y) * 0.68;
		vec3 cliff = look(rock_diff, q, qx, qy, 0.19).rgb;
		c = mix(c, mix(cliff, vec3(dot(cliff, vec3(0.4))) * vec3(0.98, 0.95, 0.86), 0.78) * rock_tone, rock);
		bumps = mix(bumps, look(rock_nor, q, qx, qy, 0.19).xyz, rock);
	}
	c *= sea_light(wpos.y);
	if (under > 0.0) c *= mix(1.0, 0.78 + 1.1 * sea_caustics(noise, wpos, time), under);
	ALBEDO = c;
	NORMAL_MAP = bumps;
	NORMAL_MAP_DEPTH = mix(0.55, 1.2, max(jungle, rock));
	ROUGHNESS = mix(1.0, 0.32, wet * 0.8);
	SPECULAR = mix(0.12, 0.45, wet);
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
