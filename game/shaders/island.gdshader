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

void fragment() {
	vec2 p = wpos.xz;
	float grain = texture(noise, p * 0.09).r;
	float broad = texture(noise, p * 0.023).r;
	float l = dot(texture(sand_diff, p * 0.23).rgb, vec3(0.4));
	vec3 sand = mix(vec3(0.60, 0.50, 0.35), vec3(0.90, 0.80, 0.60), clamp(l * 2.1, 0.0, 1.0)) * (0.88 + 0.22 * broad);
	// The last wave leaves the sand dark and shiny.
	float wet = 1.0 - smoothstep(0.10, 0.34, own.y + (grain - 0.5) * 0.10);
	wet *= smoothstep(-1.6, -0.2, own.y);
	sand = mix(sand, sand * vec3(0.52, 0.49, 0.46) + texture(wet_diff, p * 0.2).rgb * 0.10, wet);
	float jungle = smoothstep(0.30, 0.70, COLOR.r + (grain - 0.5) * 0.7);
	vec3 litter = texture(leaves_diff, p * 0.31).rgb * vec3(0.52, 0.62, 0.34);
	// Moss and short grass keep the grain of the litter, in greens.
	float blades = dot(texture(leaves_diff, p * 0.47 + 0.3).rgb, vec3(0.4)) + dot(texture(leaves_diff, p.yx * 1.3).rgb, vec3(0.25));
	vec3 grass = mix(vec3(0.045, 0.080, 0.018), vec3(0.20, 0.27, 0.075), clamp(blades * 1.5 - 0.12, 0.0, 1.0)) * (0.75 + 0.5 * grain);
	vec3 c = mix(sand, mix(litter, grass, smoothstep(0.42, 0.62, broad)), jungle);
	vec3 soil = texture(soil_diff, p * 0.35).rgb * vec3(1.15, 1.0, 0.8);
	c = mix(c, mix(sand, soil, 0.55), smoothstep(0.2, 0.7, COLOR.g + (grain - 0.5) * 0.4));
	float rock = smoothstep(0.17, 0.30, 1.0 - wn.y + (grain - 0.5) * 0.12) * smoothstep(0.8, 2.0, own.y);
	vec3 cliff = texture(rock_diff, p * 0.19 + wpos.y * 0.13).rgb;
	c = mix(c, mix(cliff, vec3(dot(cliff, vec3(0.4))) * vec3(0.98, 0.95, 0.86), 0.78), rock);
	// Down in the lagoon: ripples, then the colour of the open sea floor.
	float under = smoothstep(0.0, -1.2, own.y);
	float ripple = 0.5 + 0.5 * sin(p.x * 2.6 + p.y * 1.1 + broad * 14.0);
	c = mix(c, vec3(0.90, 0.83, 0.65) * (0.70 + 0.16 * ripple + l * 0.25), under);
	ALBEDO = c * sea_light(wpos.y) * mix(1.0, 0.78 + 1.1 * sea_caustics(noise, wpos, time), under);
	NORMAL_MAP = mix(mix(texture(sand_nor, p * 0.23).xyz, texture(leaves_nor, p * 0.31).xyz, jungle), texture(rock_nor, p * 0.19 + wpos.y * 0.13).xyz, rock);
	NORMAL_MAP_DEPTH = mix(0.55, 1.2, max(jungle, rock));
	ROUGHNESS = mix(1.0, 0.32, wet * 0.8);
	SPECULAR = mix(0.12, 0.45, wet);
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
