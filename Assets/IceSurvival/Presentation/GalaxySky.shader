Shader "IceSurvival/Galaxy Sky"
{
    Properties
    {
        _MainTex ("Star panorama", 2D) = "white" {}
        _Exposure ("Brightness", Range(0, 4)) = 1.35
        _Rotation ("Rotation", Range(0, 360)) = 0
    }
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            sampler2D _MainTex;
            float _Exposure, _Rotation;
            struct v2f { float4 position : SV_POSITION; float3 direction : TEXCOORD0; };
            v2f vert(float4 vertex : POSITION)
            {
                v2f o;
                o.position = UnityObjectToClipPos(vertex);
                o.direction = vertex.xyz;
                return o;
            }
            half4 frag(v2f i) : SV_Target
            {
                float3 direction = normalize(i.direction);
                float2 uv = float2(atan2(direction.x, direction.z) / (2 * UNITY_PI) + 0.5 + _Rotation / 360,
                                   asin(clamp(direction.y, -1, 1)) / UNITY_PI + 0.5);
                return half4(tex2D(_MainTex, uv).rgb * _Exposure, 1);
            }
            ENDCG
        }
    }
}
