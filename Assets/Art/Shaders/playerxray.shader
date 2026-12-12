#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth );

#include "sbox/common_features.slangh"
#include "sbox/shared.slangh"

DynamicCombo( D_OUTLINE_PASS, 0..1, Sys( ALL ) );

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"
};

#include "sbox/vertex.slangh"
#include "sbox/view.slangh"
#include "sbox/classes/depth.slangh"

RenderState( DepthEnable, true );
RenderState( DepthWriteEnable, true );
RenderState( CullMode, BACK );

Texture2D SceneColor < Attribute( "ColorTexture" ); SrgbRead( true ); >;
float4 HiddenColor < Attribute( "ObscuredColor" ); >;
float DepthTolerance < Default( 2.0 ); Range( 0.0, 20.0 ); UiGroup( "XRay" ); >;

[shader( "vertex" )]
PixelInput MainVs( VertexInput input )
{
	return FinalizeVertex( ProcessVertex( input ) );
}

[shader( "pixel" )]
float4 MainPs( PixelInput input ) : SV_Target
{
	// HighlightOutline also requests an exterior pass. Only draw the mesh.
	#if D_OUTLINE_PASS == 1
		discard;
	#endif

	float2 pixel = input.vPositionSs.xy - g_vViewportOffset;
	float2 uv = CalculateViewportUv( input.vPositionSs.xy );
	float4 scene = SceneColor.Sample( g_sPointWrap, uv );
	float playerDepth = Depth::Linearize( input.vPositionSs.z, pixel );
	float bias = max( DepthTolerance, fwidth( playerDepth ) );
	float depth = Depth::GetNormalized( pixel );

	// Reversed Z: keep the farthest depth across eight directions at both radii.
	[unroll]
	for ( int radius = 1; radius <= 2; ++radius )
	{
		float2 x = float2( radius, 0 );
		float2 y = float2( 0, radius );

		depth = min( depth, Depth::GetNormalized( pixel + x ) );
		depth = min( depth, Depth::GetNormalized( pixel - x ) );
		depth = min( depth, Depth::GetNormalized( pixel + y ) );
		depth = min( depth, Depth::GetNormalized( pixel - y ) );

		depth = min( depth, Depth::GetNormalized( pixel + x + y ) );
		depth = min( depth, Depth::GetNormalized( pixel + x - y ) );
		depth = min( depth, Depth::GetNormalized( pixel - x + y ) );
		depth = min( depth, Depth::GetNormalized( pixel - x - y ) );
	}

	if ( depth <= 0.0 || playerDepth - Depth::Linearize( depth, pixel ) <= bias )
		return scene;

	return lerp( scene, float4( HiddenColor.rgb, 1.0 ), HiddenColor.a );
}
