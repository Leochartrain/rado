shader_type spatial;
render_mode shadows_disabled;
// Rocks and corals: a texture projected from three sides, tinted per instance, weed on what faces up.
#include "water.gdshaderinc"
uniform sampler2D diff : source_color, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D nor : hint_normal, repeat_enable, filter_linear_mipmap_anisotropic;
uniform sampler2D noise : repeat_enable, filter_linear_mipmap;
uniform float scale = 0.3;
uniform float weed = 0.6;
uniform float bump = 1.0;
uniform float grey = 0.0; // takes the rust out of the rock
uniform float time = 0.0;
varying vec3 wpos;
varying vec3 wn;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
}

void fragment() {
	vec3 n = normalize(wn);
	vec3 w = pow(abs(n), vec3(4.0));
	w /= w.x + w.y + w.z;
	vec3 p = wpos * scale;
	vec3 c = texture(diff, p.zy).rgb * w.x + texture(diff, p.xz).rgb * w.y + texture(diff, p.xy).rgb * w.z;
	vec2 tx = texture(nor, p.zy).xy * 2.0 - 1.0, ty = texture(nor, p.xz).xy * 2.0 - 1.0, tz = texture(nor, p.xy).xy * 2.0 - 1.0;
	n = normalize(n + (vec3(0.0, tx.y, tx.x) * w.x + vec3(ty.x, 0.0, ty.y) * w.y + vec3(tz.x, tz.y, 0.0) * w.z) * bump);
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	float g = texture(noise, wpos.xz * 0.21 + wpos.y * 0.13).r;
	c = mix(c, vec3(dot(c, vec3(0.4))) * vec3(0.92, 0.93, 0.88), grey) * COLOR.rgb;
	c = mix(c, vec3(0.11, 0.16, 0.07) * (0.5 + g), smoothstep(0.35, 0.85, n.y + (g - 0.5) * 1.2) * weed);
	ALBEDO = c * sea_light(wpos.y) * (0.80 + 1.0 * sea_caustics(noise, wpos, time) * max(n.y, 0.0));
	ROUGHNESS = 0.95;
	SPECULAR = 0.15;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
