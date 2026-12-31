shader_type canvas_item;

// 拍立得内圈暖 vignette：边缘轻轻压暗，夜景和室内都能贴进纸框。
void fragment() {
	vec4 tex = texture(TEXTURE, UV);
	vec2 p = UV * 2.0 - 1.0;
	float r = length(p * vec2(1.0, 1.04));
	float vig = smoothstep(1.18, 0.42, r);
	vec3 warm = mix(vec3(0.78, 0.68, 0.54), vec3(1.0), vig);
	COLOR = vec4(tex.rgb * warm, tex.a);
}
