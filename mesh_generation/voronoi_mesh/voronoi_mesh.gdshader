shader_type spatial;
//render_mode wireframe;

uniform vec4 stone_color: source_color;


void vertex() {
	// Called for every vertex the material is visible on.
}

void fragment() {
	ALBEDO = stone_color.rgb;
}

//void light() {
//	// Called for every pixel for every light affecting the material.
//	// Uncomment to replace the default light processing function with this one.
//}
