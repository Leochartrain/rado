shader_type spatial;
render_mode cull_disabled, shadows_disabled, specular_disabled;
// A whole island seen from far away, in one mesh coloured by vertex.
#include "water.gdshaderinc"
varying vec3 wpos;

void vertex() {
	wpos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
	ALBEDO = COLOR.rgb * sea_light(wpos.y);
	ROUGHNESS = 1.0;
	FOG = sea_fog(wpos - CAMERA_POSITION_WORLD);
}
