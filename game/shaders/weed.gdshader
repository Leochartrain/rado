shader_type spatial;
render_mode cull_disabled, shadows_disabled;
// Tufts and kelp. UV.y is the height along the plant, 0 at the root; it bends more and more toward the top.
#include "water.gdshaderinc"
uniform float time = 0.0;
uniform float bend = 0.16;
uniform vec2 current = vec2(0.0); // where the sea goes: the kelp leans that way
uniform vec3 low : source_color = vec3(0.21, 0.29, 0.19);
uniform vec3 high : source_color = vec3(0.51, 0.58, 0.33);
uniform float reach = 60.0; // plants shrink away before the last chunk ends
varying vec3 wpos;

void vertex() {
	vec3 base = MODEL_MATRIX[3].xyz;
	float h = UV.y;
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	float f = time * 0.9 + base.x * 0.4 + base.z * 0.3 - h * 3.0;
	wpos.xz += (vec2(sin(f), cos(f * 0.8)) + current * 3.5) * bend * h * h;
	float far = smoothstep(reach, reach - 12.0, distance(base.xz, CAMERA_POSITION_WORLD.xz));
	wpos = mix(base, wpos, far);
	VERTEX = (VIEW_MATRIX * vec4(wpos, 1.0)).xyz;
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	POSITION = PROJECTION_MATRIX * vec4(VERTEX, 1.0);
}
void fragment() {
	vec3 c = mix(low, high, UV.y) * (0.75 + 0.5 * abs(UV.x - 0.5)) * COLOR.rgb;
	// Lit from above on both faces: light goes through the blades.
	NORMAL = normalize((VIEW_MATRIX * vec4(0.0, 1.0, 0.0, 0.0)).xyz);
	c *= FRONT_FACING ? 1.0 : 0.82;
	ALBEDO = c * sea_light(wpos.y);
	BACKLIGHT = c * 0.8;
	ROUGHNESS = 0.6;
	SPECULAR = 0.2;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
