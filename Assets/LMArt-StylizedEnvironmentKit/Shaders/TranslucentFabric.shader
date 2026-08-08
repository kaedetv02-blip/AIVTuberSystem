//--------------------------------------------
//Stylized Environment Kit
//LittleMarsh CG ART
//version1.5.0
//--------------------------------------------

Shader "LMArtShader/TranslucentFabric"
{
    Properties
    {
		[NoScaleOffset] _AlbedoTex("Albedo Tex", 2D) = "white" {}

		[NoScaleOffset]_NormalMap("Normal Map", 2D) = "bump" {}
		_NormalScale("Normal Scale", Range(0,1)) = 1.0

		[Space(16)][Header(Translucent)]
		[Space(7)]
		[HDR]_TransColor("Translucent Color", Color) = (1, 1, 1, 1)
		[NoScaleOffset]_TransTex("Translucent ColorTex", 2D) = "white" {}
		_TransArea("Translucent Range", Range(0.01,1)) = 0.5
		_TransPower("Translucent Scale", Range(0,1)) = 1.0

		[Space(16)][Header(Specular)]
		[Space(7)]
		[Toggle(USE_SP)]_UseSpecular("Use Specular", Float) = 1.0
		[HDR]_SpecularColor("Specular Color", Color) = (1, 1, 1, 1)
		[NoScaleOffset]_SpecularTex("Specular ColorTex", 2D) = "white" {}
		_Shininess("Shininess", Range(1,96)) = 12
		_SpecularPower("Specular Power", Range(0,3)) = 1.0
    }
    SubShader
    {
        

        Pass
        {
			Tags {
			"LightMode" = "ForwardBase"
			"Queue" = "Geometry"
			"RenderType" = "Opaque"
			}

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
			#pragma multi_compile_fwdbase_fullshadows
            #pragma multi_compile_fog
			#pragma shader_feature _ USE_SP
			#include "LMArtShader.cginc"

            struct appdata
            {
				float4 vertex : POSITION;
				float3 normal : NORMAL;
				float4 texcoord : TEXCOORD0;
				float4 tangent : TANGENT;
				#ifdef LIGHTMAP_ON
					half4 texcoord1 : TEXCOORD1;
				#endif
				#ifdef DYNAMICLIGHTMAP_ON
					half4 texcoord2 : TEXCOORD2;
				#endif

				UNITY_VERTEX_INPUT_INSTANCE_ID//VR
            };

            struct v2f
            {
				float2 uv : TEXCOORD0;
				SHADOW_COORDS(1)
				UNITY_FOG_COORDS(2)
				float4 pos : SV_POSITION;
				float3 tspace0 : TEXCOORD3;
				float3 tspace1 : TEXCOORD4;
				float3 tspace2 : TEXCOORD5;
				half3 ambient : COLOR0;
				#ifdef USE_SP
					float3 viewDir : TEXCOORD6;
				#endif
				float3 worldPos : TEXCOORD7;
				#ifdef LIGHTMAP_ON
					half2 uv2 : TEXCOORD8;
				#endif
				#ifdef DYNAMICLIGHTMAP_ON
					half2 uv3 : TEXCOORD9;
				#endif
				half4 lightDir : TEXCOORD10;

				UNITY_VERTEX_OUTPUT_STEREO//VR
            };


            v2f vert (appdata v)
            {
                v2f o;

				UNITY_SETUP_INSTANCE_ID(v); //VR
				UNITY_INITIALIZE_OUTPUT(v2f, o); //VR
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); //VR

				o.pos = UnityObjectToClipPos(v.vertex);
				o.uv = v.texcoord;

				half3 worldNormal = UnityObjectToWorldNormal(v.normal);
				float3x3 tspaceC = tspace(worldNormal, v.normal, v.tangent);
				o.tspace0 = tspaceC[0];
				o.tspace1 = tspaceC[1];
				o.tspace2 = tspaceC[2];

				#ifdef USE_SP
					o.viewDir = normalize(WorldSpaceViewDir(v.vertex));
				#endif
				o.worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
				o.lightDir = half4(normalize(_WorldSpaceLightPos0.xyz), _WorldSpaceLightPos0.w);
				o.ambient = lerp(ShadeSH9(half4(worldNormal, 1)), 0, o.lightDir.w);

				TRANSFER_SHADOW(o)
				UNITY_TRANSFER_FOG(o, o.pos);

				#ifdef LIGHTMAP_ON
					o.uv2 = v.texcoord1.xy * unity_LightmapST.xy + unity_LightmapST.zw;
				#endif
				#ifdef DYNAMICLIGHTMAP_ON
					o.uv3 = v.texcoord2.xy * unity_DynamicLightmapST.xy + unity_DynamicLightmapST.zw;
				#endif
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);//VR

				fixed4 col = tex2D(_AlbedoTex, i.uv);

				half3 tNormal = UnpackScaleNormal(tex2D(_NormalMap, i.uv), _NormalScale);
				half3 wNormal = worldNormal(i.tspace0, i.tspace1, i.tspace2, tNormal);

				fixed shadow = SHADOW_ATTENUATION(i);
				fixed atten = 0;
				fixed lightCal = lerp(shadow, atten, i.lightDir.w);

				fixed4 transTex = tex2D(_TransTex, i.uv);

				half3 specular = fixed3(0, 0, 0);
				#ifdef USE_SP
					fixed4 specularTex = tex2D(_SpecularTex, i.uv);
					specular = computeSpecular(i.lightDir.xyz, wNormal, i.viewDir, specularTex, lightCal);
				#endif

				half3 lightmap = half3(0, 0, 0);
				half lightmask = 1.0;

				#ifdef LIGHTMAP_ON
					lightmap = computeLightmap(lightmap, i.uv2, wNormal);
				#endif
				#ifdef DYNAMICLIGHTMAP_ON
					lightmap = computeDynamicLightmap(lightmap, i.uv3, wNormal);
				#endif

				//DistanceShadowmask and Shadowmask
				#if defined (LIGHTMAP_ON) && defined (SHADOWS_SHADOWMASK)
					lightmask = computeShadowmask(lightmask, i.uv2, i.worldPos, shadow);
					col.rgb = lightmapLFCol(col.rgb, i.lightDir.xyz, wNormal, lightCal, specular, transTex * 0.6, lightmap, lightmask);
				//Subtractive
				#elif defined (LIGHTMAP_ON) && defined(LIGHTMAP_SHADOW_MIXING)
					col.rgb *= lightmap;
				//Baked Indirect
				#elif defined (LIGHTMAP_ON)
					col.rgb = lightmapTFCol(col.rgb, i.lightDir.xyz, wNormal, lightCal, specular, transTex * 0.6, lightmap, lightmask);
				#else
					col = computeTFCol(col, i.ambient, i.lightDir.xyz, wNormal, lightCal, specular, transTex * 0.6);
				#endif

				UNITY_APPLY_FOG(i.fogCoord, col);

				return col;
            }
            ENDCG
        }

		Pass
		{
			Tags {
			"LightMode" = "ForwardAdd"
			"Queue" = "Geometry"
			"RenderType" = "Opaque"
			}
			Blend One One

			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_fwdadd_fullshadows
			#pragma multi_compile_fog
			#pragma shader_feature _ USE_SP
			#include "LMArtShader.cginc"

			struct appdata
			{
				float4 vertex : POSITION;
				float3 normal : NORMAL;
				float4 texcoord : TEXCOORD0;
				float4 tangent : TANGENT;
				#ifdef LIGHTMAP_ON
					half4 texcoord1 : TEXCOORD1;
				#endif

				UNITY_VERTEX_INPUT_INSTANCE_ID//VR
			};

			struct v2f
			{
				float2 uv : TEXCOORD0;
				//SHADOW_COORDS(1)
				UNITY_FOG_COORDS(2)
				float4 pos : SV_POSITION;
				float3 tspace0 : TEXCOORD3;
				float3 tspace1 : TEXCOORD4;
				float3 tspace2 : TEXCOORD5;
				half3 ambient : COLOR0;
				#ifdef USE_SP
					float3 viewDir : TEXCOORD6;
				#endif
				LIGHTING_COORDS(8, 9)
				half4 lightDir : TEXCOORD10;

				UNITY_VERTEX_OUTPUT_STEREO//VR
			};


			v2f vert(appdata v)
			{
				v2f o;

				UNITY_SETUP_INSTANCE_ID(v); //VR
				UNITY_INITIALIZE_OUTPUT(v2f, o); //VR
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); //VR

				o.pos = UnityObjectToClipPos(v.vertex);
				o.uv = v.texcoord;

				half3 worldNormal = UnityObjectToWorldNormal(v.normal);
				float3x3 tspaceC = tspace(worldNormal, v.normal, v.tangent);
				o.tspace0 = tspaceC[0];
				o.tspace1 = tspaceC[1];
				o.tspace2 = tspaceC[2];

				#ifdef USE_SP
					o.viewDir = normalize(WorldSpaceViewDir(v.vertex));
				#endif
				half3 worldPos = mul(unity_ObjectToWorld, v.vertex).xyz;
				o.lightDir = half4(normalize(lerp(_WorldSpaceLightPos0.xyz, (_WorldSpaceLightPos0.xyz - worldPos), _WorldSpaceLightPos0.w)), _WorldSpaceLightPos0.w);
				o.ambient = lerp(ShadeSH9(half4(worldNormal, 1)), 0, o.lightDir.w);
				
				UNITY_TRANSFER_FOG(o, o.pos);
				TRANSFER_VERTEX_TO_FRAGMENT(o);

				return o;
			}

			fixed4 frag(v2f i) : SV_Target
			{
				UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);//VR

				fixed4 col = tex2D(_AlbedoTex, i.uv);

				half3 tNormal = UnpackScaleNormal(tex2D(_NormalMap, i.uv), _NormalScale);
				half3 wNormal = worldNormal(i.tspace0, i.tspace1, i.tspace2, tNormal);

				fixed shadow = 1.0;
				fixed atten = LIGHT_ATTENUATION(i);
				fixed lightCal = lerp(shadow, atten, i.lightDir.w);

				fixed4 transTex = tex2D(_TransTex, i.uv);

				half3 specular = fixed3(0, 0, 0);
				#ifdef USE_SP
					fixed4 specularTex = tex2D(_SpecularTex, i.uv);
					specular = computeSpecular(i.lightDir.xyz, wNormal, i.viewDir, specularTex, lightCal);
				#endif

				col = computeTFCol(col, i.ambient, i.lightDir.xyz, wNormal, lightCal, specular, transTex * 0.6);

				UNITY_APPLY_FOG(i.fogCoord, col);

				return col;
			}
			ENDCG
		}

		Pass
		{
			Tags {
			"LightMode" = "ShadowCaster"
			}

			ZWrite On ZTest LEqual

			CGPROGRAM
			#pragma vertex vert
			#pragma fragment frag
			#pragma multi_compile_shadowcaster
			#include "UnityCG.cginc"

			struct appdata {
				float4 vertex : POSITION;
				float3 normal : NORMAL;

				UNITY_VERTEX_INPUT_INSTANCE_ID//VR
			};

			struct v2f
			{
				V2F_SHADOW_CASTER;

				UNITY_VERTEX_OUTPUT_STEREO//VR
			};


			v2f vert(appdata v)
			{
				v2f o;

				UNITY_SETUP_INSTANCE_ID(v); //VR
				UNITY_INITIALIZE_OUTPUT(v2f, o); //VR
				UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o); //VR

				TRANSFER_SHADOW_CASTER_NORMALOFFSET(o)

				return o;
			}

			float4 frag(v2f i) : SV_Target
			{
				//UNITY_SETUP_INSTANCE_ID(i); //VR
				//UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(i);//VR

				SHADOW_CASTER_FRAGMENT(i)
			}
			ENDCG
		}
    }
}
