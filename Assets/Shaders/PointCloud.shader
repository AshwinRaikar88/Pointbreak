Shader "Pointbreak/PointCloud"
{
    Properties
    {
        _PointSize  ("Point Size", Float)  = 0.01
        _Attenuate  ("Size Attenuation", Int) = 1
    }

    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite On
        Cull Off

        Pass
        {
            CGPROGRAM
            #pragma vertex   vert
            #pragma fragment frag
            #pragma target   4.5

            #include "UnityCG.cginc"

            // ----- GPU buffers (set from C#) -----
            StructuredBuffer<float3> _Positions;
            StructuredBuffer<uint>   _Colors;     // RGBA packed
            StructuredBuffer<uint>   _Visible;    // 0 = erased

            float4x4 _TRS;       // cumulative transform for translate/rotate
            float    _PointSize;
            int      _Attenuate;

            struct v2f
            {
                float4 pos    : SV_POSITION;
                float4 col    : COLOR;
                float2 uv     : TEXCOORD0;   // used for circle clipping
                float  alive  : TEXCOORD1;
            };

            v2f vert(uint vid : SV_VertexID, uint iid : SV_InstanceID)
            {
                // Each instance is a point; we synthesise a billboard quad (6 verts).
                // Quad vertex offsets in clip-space
                static const float2 corners[6] = {
                    float2(-1,-1), float2( 1,-1), float2( 1, 1),
                    float2(-1,-1), float2( 1, 1), float2(-1, 1)
                };

                float2 corner = corners[vid];

                // World-space position from buffer, apply TRS
                float3 worldPos = mul(_TRS, float4(_Positions[iid], 1.0)).xyz;

                // Clip-space centre
                float4 clipPos = mul(UNITY_MATRIX_VP, float4(worldPos, 1.0));

                // Billboard offset in clip space
                float size = _PointSize;
                if (_Attenuate)
                    size = size / max(clipPos.w, 0.0001);
                else
                    size = size * 0.001;   // fixed screen-space

                clipPos.xy += corner * size;

                // Unpack colour
                uint packed = _Colors[iid];
                float4 col  = float4(
                    (packed & 0xFF)         / 255.0,
                    ((packed >> 8)  & 0xFF) / 255.0,
                    ((packed >> 16) & 0xFF) / 255.0,
                    ((packed >> 24) & 0xFF) / 255.0
                );

                v2f o;
                o.pos   = clipPos;
                o.col   = col;
                o.uv    = corner;
                o.alive = (float)_Visible[iid];
                return o;
            }

            fixed4 frag(v2f i) : SV_Target
            {
                // Discard erased points
                clip(i.alive - 0.5);

                // Circular point (discard corners of the quad)
                float d = dot(i.uv, i.uv);
                clip(1.0 - d);

                // Soft edge
                float alpha = 1.0 - smoothstep(0.7, 1.0, d);
                return fixed4(i.col.rgb, alpha);
            }
            ENDCG
        }
    }
}
