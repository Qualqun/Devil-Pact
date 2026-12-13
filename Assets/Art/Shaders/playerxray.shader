#include "sbox/pass.slangh"

Mode( Forward );
Mode( Depth );

#include "sbox/common_features.slangh"
#include "sbox/shared.slangh"

DynamicCombo( D_OUTLINE_PASS, 0..1, Sys( ALL ) );

// Vertex expansion, stencil and edge coverage adapted from the s&box ObjectHighlight shader.
#define OUTLINE_INSIDE 0
#define OUTLINE_OUTSIDE 1

struct VertexInput
{
	#include "sbox/common_vertex_input.slangh"
};

struct PixelInput
{
	#include "sbox/common_pixel_input.slangh"

	#if ( D_OUTLINE_PASS == OUTLINE_OUTSIDE )
		// In pixels: where this is, the edge's ends and the outline's width
		noperspective float2 vOutlinePixel : TEXCOORD8;
		nointerpolation float4 vOutlineEdge : TEXCOORD9;
		nointerpolation float flOutlineRadius : TEXCOORD10;
	#endif
};

#include "sbox/vertex.slangh"

#if ( D_OUTLINE_PASS == OUTLINE_OUTSIDE )

// Vertices 0-3, 6-9 and 12-15 form the three edge quads. Repeated vertices join them into a single strip.
ExpandPrimitives( TRIANGLES, 16, TRIANGLE_STRIP );

float OutlinePixels < Default( 2.0 ); Range( 0.5, 6.0 ); UiGroup( "XRay" ); >;

struct CornerInputs
{
	float3 vPositionOs1 : POSITION4;
	float2 vTexCoord1 : TEXCOORD4;
	float2 vTexCoord21 : TEXCOORD5;
	float4 vNormalOs1 : NORMAL4;
	#if ( VS_INPUT_HAS_TANGENT_BASIS )
		float4 vTangentUOs_flTangentVSign1 : TANGENT4;
	#endif

	float3 vPositionOs2 : POSITION8;
	float2 vTexCoord2 : TEXCOORD8;
	float2 vTexCoord22 : TEXCOORD9;
	float4 vNormalOs2 : NORMAL8;
	#if ( VS_INPUT_HAS_TANGENT_BASIS )
		float4 vTangentUOs_flTangentVSign2 : TANGENT8;
	#endif

	uint nBoneIndex1 : BLENDINDICES4;
	uint nBoneIndex2 : BLENDINDICES8;

	// TEXCOORD15 exceeds the per-corner semantic range. Skinned meshes also supply the cache index in the unused
	// lightmap slot TEXCOORD3, offset by four or eight here.
	#if ( D_CS_VERTEX_ANIMATION )
		float nVertexCacheIndex1 : TEXCOORD7;
		float nVertexCacheIndex2 : TEXCOORD11;
	#endif
};

VertexInput CornerInput( VertexInput i, CornerInputs c, uint nCorner )
{
	VertexInput v = i;
	if ( nCorner == 1 )
	{
		v.vPositionOs = c.vPositionOs1;
		v.vTexCoord = c.vTexCoord1;
		v.vTexCoord2 = c.vTexCoord21;
		v.vNormalOs = c.vNormalOs1;
		#if ( VS_INPUT_HAS_TANGENT_BASIS )
			v.vTangentUOs_flTangentVSign = c.vTangentUOs_flTangentVSign1;
		#endif
		v.nBoneIndex = c.nBoneIndex1;
		#if ( D_CS_VERTEX_ANIMATION )
			v.nVertexCacheIndex = c.nVertexCacheIndex1;
		#endif
	}
	else if ( nCorner == 2 )
	{
		v.vPositionOs = c.vPositionOs2;
		v.vTexCoord = c.vTexCoord2;
		v.vTexCoord2 = c.vTexCoord22;
		v.vNormalOs = c.vNormalOs2;
		#if ( VS_INPUT_HAS_TANGENT_BASIS )
			v.vTangentUOs_flTangentVSign = c.vTangentUOs_flTangentVSign2;
		#endif
		v.nBoneIndex = c.nBoneIndex2;
		#if ( D_CS_VERTEX_ANIMATION )
			v.nVertexCacheIndex = c.nVertexCacheIndex2;
		#endif
	}

	return v;
}

// Expand half a pixel beyond the radius for antialiasing. Edges crossing behind the camera stay degenerate.
PixelInput OutlineCorner( PixelInput o, float4 vA4, float4 vB4, uint nCorner, float flRadius )
{
	bool bEnd = nCorner >= 2;

	float2 vHalfViewport = 0.5 / g_vInvViewportSize;
	float2 vA = vA4.xy / vA4.w * vHalfViewport;
	float2 vB = vB4.xy / vB4.w * vHalfViewport;
	float2 vAlong = vB - vA;
	float flLength = length( vAlong );
	vAlong = flLength > 1e-4 ? vAlong / flLength : float2( 1, 0 );
	float2 vAcross = float2( -vAlong.y, vAlong.x );
	float flHalf = flRadius + 0.5;

	float2 vPixel = ( bEnd ? vB + vAlong * flHalf : vA - vAlong * flHalf ) + vAcross * ( ( nCorner & 1 ) != 0 ? -flHalf : flHalf );
	if ( vA4.w > 0.01 && vB4.w > 0.01 ) o.vPositionPs.xy = vPixel / vHalfViewport * o.vPositionPs.w;

	o.vOutlinePixel = vPixel;
	o.vOutlineEdge = float4( vA, vB );
	o.flOutlineRadius = flRadius;
	return o;
}

[shader( "vertex" )] PixelInput MainVs( VertexInput i, CornerInputs c, uint nStripVertex : SV_VertexID )
{
	uint s = min( nStripVertex, 15u );
	uint nEdge = s < 5 ? 0 : ( s < 11 ? 1 : 2 );
	uint nQuadCorner = s < 4 ? s : s == 4 ? 3 : s <= 6 ? 0 : s <= 9 ? s - 6 : s == 10 ? 3 : s <= 12 ? 0 : s - 12;

	bool bEnd = nQuadCorner >= 2;
	uint nA = nEdge, nB = ( nEdge + 1 ) % 3;
	PixelInput o = FinalizeVertex( ProcessVertex( CornerInput( i, c, bEnd ? nB : nA ) ) );
	float4 vOther = FinalizeVertex( ProcessVertex( CornerInput( i, c, bEnd ? nA : nB ) ) ).vPositionPs;
	return OutlineCorner( o, bEnd ? vOther : o.vPositionPs, bEnd ? o.vPositionPs : vOther, nQuadCorner, OutlinePixels );
}

#else

[shader( "vertex" )] PixelInput MainVs( VertexInput i )
{
	PixelInput o = ProcessVertex( i );
	return FinalizeVertex( o );
}

#endif // D_OUTLINE_PASS

#include "sbox/view.slangh"
#include "sbox/classes/depth.slangh"

RenderState( DepthWriteEnable, true );
RenderState( DepthEnable, true );
RenderState( ColorWriteEnable0, RGBA );

RenderState( CullMode, NONE );

RenderState( StencilEnable, true );
RenderState( StencilRef, 1 );

#if D_OUTLINE_PASS == OUTLINE_INSIDE
	RenderState( StencilPassOp, REPLACE );
	RenderState( BackStencilPassOp, REPLACE );
	RenderState( StencilFunc, ALWAYS );
	RenderState( BackStencilFunc, ALWAYS );
#else
	RenderState( StencilPassOp, KEEP );
	RenderState( StencilFunc, NOT_EQUAL );
	RenderState( BackStencilFunc, NOT_EQUAL );
#endif

Texture2D SceneColor < Attribute( "ColorTexture" ); SrgbRead( true ); >;
float4 HiddenColor < Attribute( "ObscuredColor" ); >;
float DepthTolerance < Default( 2.0 ); Range( 0.0, 20.0 ); UiGroup( "XRay" ); >;

#if ( D_OUTLINE_PASS == OUTLINE_OUTSIDE )
// Coverage falls over one pixel centred on the outline radius, as in ui/hud/line.shader.
float OutlineCoverage( PixelInput i )
{
	float2 vA = i.vOutlineEdge.xy;
	float2 vEdge = i.vOutlineEdge.zw - vA;
	float t = saturate( dot( i.vOutlinePixel - vA, vEdge ) / max( dot( vEdge, vEdge ), 1e-6 ) );
	float flDistance = length( i.vOutlinePixel - ( vA + t * vEdge ) );
	return saturate( i.flOutlineRadius + 0.5 - flDistance );
}
#endif

#if ( D_OUTLINE_PASS == OUTLINE_OUTSIDE )
[shader( "pixel" )] float4 MainPs( PixelInput i, out float flDepth : SV_Depth ): SV_Target
#else
[shader( "pixel" )] float4 MainPs( PixelInput i ): SV_Target
#endif
{
	float2 pixel = i.vPositionSs.xy - g_vViewportOffset;
	float2 uv = CalculateViewportUv( i.vPositionSs.xy );
	float4 scene = SceneColor.Sample( g_sPointWrap, uv );
	float playerDepth = Depth::Linearize( i.vPositionSs.z, pixel );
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

	float opacity = HiddenColor.a;

	#if D_OUTLINE_PASS == OUTLINE_OUTSIDE
		float coverage = OutlineCoverage( i );

		// Prefer the most opaque edge when several triangles cover a pixel.
		flDepth = coverage * 0.999 + saturate( i.vPositionSs.z ) * 0.001;
		opacity *= coverage;
	#endif

	if ( depth <= 0.0 || playerDepth - Depth::Linearize( depth, pixel ) <= bias )
		return scene;

	return lerp( scene, float4( HiddenColor.rgb, 1.0 ), opacity );
}
