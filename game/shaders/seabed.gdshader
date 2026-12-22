shader_type spatial;
render_mode shadows_disabled;
#include "floor.gdshaderinc"
#include "water.gdshaderinc"
uniform sampler2D sand_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D sand_nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D rock_nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D coral_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float caustic_time = 0.0;
varying vec3 wpos;
varying vec3 wn;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wpos.y = floor_height(wpos.xz);
	VERTEX.y = wpos.y - MODEL_MATRIX[3].y;
	float e = 0.6;
	wn = normalize(vec3(floor_height(wpos.xz - vec2(e, 0.0)) - floor_height(wpos.xz + vec2(e, 0.0)), 2.0 * e,
		floor_height(wpos.xz - vec2(0.0, e)) - floor_height(wpos.xz + vec2(0.0, e))));
	NORMAL = wn;
	TANGENT = vec3(1.0, 0.0, 0.0);
	BINORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	float l = dot(texture(sand_diff, wpos.xz * 0.21).rgb, vec3(0.4));
	float grain = texture(noise, wpos.xz * 0.09).r;
	float ripple = 0.5 + 0.5 * sin(wpos.x * 2.6 + wpos.z * 1.1 + texture(noise, wpos.xz * 0.03).r * 14.0);
	vec3 c = mix(vec3(0.66, 0.56, 0.40), vec3(0.93, 0.85, 0.66), clamp(l * 2.2, 0.0, 1.0)) * (0.86 + 0.14 * ripple);
	// Meadows of short weed on the plain, broken coral on the reefs, bare rock on the slopes.
	float meadow = smoothstep(0.58, 0.68, texture(noise, wpos.xz * 0.011).r + (grain - 0.5) * 0.25);
	c = mix(c, vec3(0.09, 0.15, 0.07) * (0.6 + l * 2.0), meadow);
	float reef = smoothstep(-13.0, -10.5, wpos.y + (grain - 0.5) * 3.0);
	c = mix(c, texture(coral_diff, wpos.xz * 0.23).rgb * vec3(1.15, 1.0, 0.85), reef * 0.85);
	float rock = smoothstep(0.07, 0.17, 1.0 - wn.y + (grain - 0.5) * 0.09);
	c = mix(c, texture(rock_diff, wpos.xz * 0.17).rgb * vec3(0.62, 0.66, 0.62) * (0.75 + grain * 0.5), rock);
	ALBEDO = c * sea_light(wpos.y) * (0.78 + 1.1 * sea_caustics(noise, wpos, caustic_time));
	NORMAL_MAP = mix(texture(sand_nor, wpos.xz * 0.21).xyz, texture(rock_nor, wpos.xz * 0.17).xyz, max(rock, reef * 0.6));
	NORMAL_MAP_DEPTH = mix(0.7, 1.5, rock);
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
