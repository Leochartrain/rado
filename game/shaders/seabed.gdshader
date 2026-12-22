shader_type spatial;
render_mode shadows_disabled;
// Same formula as src/Rado.Sim/Sea/Seabed.cs. Keep in sync.
uniform sampler2D sand_diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D sand_nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float caustic_time = 0.0;
varying vec3 wpos;

float floor_height(vec2 p) {
	return -14.5 + 1.6 * sin(p.x * 0.047 + 1.3 * sin(p.y * 0.021)) + 1.1 * sin(p.y * 0.063 + 0.9 * sin(p.x * 0.033))
		+ 0.35 * sin(p.x * 0.19 + p.y * 0.13);
}

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wpos.y = floor_height(wpos.xz);
	VERTEX.y = wpos.y - MODEL_MATRIX[3].y;
	float e = 0.5;
	NORMAL = normalize(vec3(floor_height(wpos.xz - vec2(e, 0.0)) - floor_height(wpos.xz + vec2(e, 0.0)), 2.0 * e,
		floor_height(wpos.xz - vec2(0.0, e)) - floor_height(wpos.xz + vec2(0.0, e))));
	TANGENT = vec3(1.0, 0.0, 0.0);
	BINORMAL = vec3(0.0, 0.0, 1.0);
}

void fragment() {
	float l = dot(texture(sand_diff, wpos.xz * 0.21).rgb, vec3(0.4));
	float patch_ = texture(noise, wpos.xz * 0.011).r;
	float weed = smoothstep(0.58, 0.68, patch_ + (texture(noise, wpos.xz * 0.09).r - 0.5) * 0.25);
	float ripple = 0.5 + 0.5 * sin(wpos.x * 2.6 + wpos.z * 1.1 + texture(noise, wpos.xz * 0.03).r * 14.0);
	vec3 sand = mix(vec3(0.66, 0.56, 0.40), vec3(0.93, 0.85, 0.66), clamp(l * 2.2, 0.0, 1.0)) * (0.86 + 0.14 * ripple);
	vec3 c = mix(sand, vec3(0.07, 0.13, 0.07) * (0.6 + l * 2.0), weed);
	// Light focused by the waves: two sheared noises whose ridges cross.
	float a = texture(noise, wpos.xz * 0.060 + vec2(caustic_time * 0.020, 0.0)).r;
	float b = texture(noise, wpos.zx * 0.071 - vec2(0.0, caustic_time * 0.017)).r;
	float web = pow(1.0 - abs(a - b) * 2.6, 9.0);
	ALBEDO = c * (0.72 + 1.1 * clamp(web, 0.0, 1.0));
	NORMAL_MAP = texture(sand_nor, wpos.xz * 0.21).xyz;
	NORMAL_MAP_DEPTH = 0.7;
	ROUGHNESS = 1.0;
	SPECULAR = 0.1;
}
