%YAML 1.1
%TAG !u! tag:unity3d.com,2011:
--- !u!48 &4800000
Shader:
  m_ObjectHideFlags: 0
  m_CorrespondingSourceObject: {fileID: 0}
  m_PrefabInstance: {fileID: 0}
  m_PrefabAsset: {fileID: 0}
  m_Name: 
  serializedVersion: 4
  m_ParsedForm:
    m_PropInfo:
      m_Props:
      - m_Name: _BaseMap
        m_Description: Base Map
        m_Attributes: []
        m_Type: 4
        m_Flags: 128
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: white
          m_TexDim: 2
      - m_Name: _BaseColor
        m_Description: Base Color
        m_Attributes: []
        m_Type: 0
        m_Flags: 256
        'm_DefValue[0]': 1
        'm_DefValue[1]': 1
        'm_DefValue[2]': 1
        'm_DefValue[3]': 1
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _BumpMap
        m_Description: Normal Map
        m_Attributes: []
        m_Type: 4
        m_Flags: 0
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: bump
          m_TexDim: 2
      - m_Name: _BumpScale
        m_Description: Normal Scale
        m_Attributes: []
        m_Type: 2
        m_Flags: 0
        'm_DefValue[0]': 1
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _Metallic
        m_Description: Metallic
        m_Attributes: []
        m_Type: 3
        m_Flags: 0
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 1
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _Roughness
        m_Description: Roughness
        m_Attributes: []
        m_Type: 3
        m_Flags: 0
        'm_DefValue[0]': 0.12
        'm_DefValue[1]': 0
        'm_DefValue[2]': 1
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _TransmissionMap
        m_Description: Transmission Map
        m_Attributes: []
        m_Type: 4
        m_Flags: 0
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: white
          m_TexDim: 2
      - m_Name: _Transmission
        m_Description: Transmission
        m_Attributes: []
        m_Type: 3
        m_Flags: 0
        'm_DefValue[0]': 0.68
        'm_DefValue[1]': 0
        'm_DefValue[2]': 1
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _ThicknessMap
        m_Description: Thickness Map
        m_Attributes: []
        m_Type: 4
        m_Flags: 0
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: white
          m_TexDim: 2
      - m_Name: _Thickness
        m_Description: Thickness
        m_Attributes: []
        m_Type: 3
        m_Flags: 0
        'm_DefValue[0]': 0.5
        'm_DefValue[1]': 0.01
        'm_DefValue[2]': 3
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _Alpha
        m_Description: Alpha
        m_Attributes: []
        m_Type: 3
        m_Flags: 0
        'm_DefValue[0]': 0.3
        'm_DefValue[1]': 0
        'm_DefValue[2]': 1
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
      - m_Name: _EmissionMap
        m_Description: Emission Map
        m_Attributes: []
        m_Type: 4
        m_Flags: 0
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: white
          m_TexDim: 2
      - m_Name: _EmissionColor
        m_Description: Emission Color
        m_Attributes: []
        m_Type: 0
        m_Flags: 16
        'm_DefValue[0]': 0
        'm_DefValue[1]': 0
        'm_DefValue[2]': 0
        'm_DefValue[3]': 0
        m_DefTexture:
          m_DefaultName: 
          m_TexDim: 1
    m_SubShaders:
    - m_Passes:
      - serializedVersion: 2
        m_NameIndices: []
        m_Type: 0
        m_State:
          serializedVersion: 2
          m_Name: 
          rtBlend0:
            srcBlend:
              val: 5
              name: <noninit>
            destBlend:
              val: 10
              name: <noninit>
            srcBlendAlpha:
              val: 5
              name: <noninit>
            destBlendAlpha:
              val: 10
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend1:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend2:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend3:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend4:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend5:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend6:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtBlend7:
            srcBlend:
              val: 1
              name: <noninit>
            destBlend:
              val: 0
              name: <noninit>
            srcBlendAlpha:
              val: 1
              name: <noninit>
            destBlendAlpha:
              val: 0
              name: <noninit>
            blendOp:
              val: 0
              name: <noninit>
            blendOpAlpha:
              val: 0
              name: <noninit>
            colMask:
              val: 15
              name: <noninit>
          rtSeparateBlend: 0
          zClip:
            val: 1
            name: <noninit>
          zTest:
            val: 4
            name: <noninit>
          zWrite:
            val: 0
            name: <noninit>
          culling:
            val: 2
            name: <noninit>
          conservative:
            val: 0
            name: <noninit>
          offsetFactor:
            val: 0
            name: <noninit>
          offsetUnits:
            val: 0
            name: <noninit>
          alphaToMask:
            val: 0
            name: <noninit>
          stencilOp:
            pass:
              val: 0
              name: <noninit>
            fail:
              val: 0
              name: <noninit>
            zFail:
              val: 0
              name: <noninit>
            comp:
              val: 8
              name: <noninit>
          stencilOpFront:
            pass:
              val: 0
              name: <noninit>
            fail:
              val: 0
              name: <noninit>
            zFail:
              val: 0
              name: <noninit>
            comp:
              val: 8
              name: <noninit>
          stencilOpBack:
            pass:
              val: 0
              name: <noninit>
            fail:
              val: 0
              name: <noninit>
            zFail:
              val: 0
              name: <noninit>
            comp:
              val: 8
              name: <noninit>
          stencilReadMask:
            val: 255
            name: <noninit>
          stencilWriteMask:
            val: 255
            name: <noninit>
          stencilRef:
            val: 0
            name: <noninit>
          fogStart:
            val: 0
            name: unity_FogStart
          fogEnd:
            val: 0
            name: unity_FogEnd
          fogDensity:
            val: 0
            name: unity_FogDensity
          fogColor:
            x:
              val: 0
              name: <noninit>
            y:
              val: 0
              name: <noninit>
            z:
              val: 0
              name: <noninit>
            w:
              val: 0
              name: <noninit>
            name: unity_FogColor
          fogMode: -1
          gpuProgramID: 26361
          m_Tags:
            tags:
              LIGHTMODE: UniversalForward
              QUEUE: Transparent
              RenderPipeline: UniversalPipeline
              RenderType: Transparent
          m_LOD: 0
          lighting: 0
        m_ProgramMask: 6
        progVertex:
          m_SubPrograms: []
          m_PlayerSubPrograms: []
          m_ParameterBlobIndices: []
          m_CommonParameters:
            m_VectorParams: []
            m_MatrixParams: []
            m_TextureParams: []
            m_BufferParams: []
            m_ConstantBuffers: []
            m_ConstantBufferBindings: []
            m_UAVParams: []
            m_Samplers: []
          m_SerializedKeywordStateMask: 00000100020003000400050006000700t
        progFragment:
          m_SubPrograms: []
          m_PlayerSubPrograms: []
          m_ParameterBlobIndices: []
          m_CommonParameters:
            m_VectorParams: []
            m_MatrixParams: []
            m_TextureParams: []
            m_BufferParams: []
            m_ConstantBuffers: []
            m_ConstantBufferBindings: []
            m_UAVParams: []
            m_Samplers: []
          m_SerializedKeywordStateMask: 00000100020003000400050006000700t
        progGeometry:
          m_SubPrograms: []
          m_PlayerSubPrograms: []
          m_ParameterBlobIndices: []
          m_CommonParameters:
            m_VectorParams: []
            m_MatrixParams: []
            m_TextureParams: []
            m_BufferParams: []
            m_ConstantBuffers: []
            m_ConstantBufferBindings: []
            m_UAVParams: []
            m_Samplers: []
          m_SerializedKeywordStateMask: 
        progHull:
          m_SubPrograms: []
          m_PlayerSubPrograms: []
          m_ParameterBlobIndices: []
          m_CommonParameters:
            m_VectorParams: []
            m_MatrixParams: []
            m_TextureParams: []
            m_BufferParams: []
            m_ConstantBuffers: []
            m_ConstantBufferBindings: []
            m_UAVParams: []
            m_Samplers: []
          m_SerializedKeywordStateMask: 
        progDomain:
          m_SubPrograms: []
          m_PlayerSubPrograms: []
          m_ParameterBlobIndices: []
          m_CommonParameters:
            m_VectorParams: []
            m_MatrixParams: []
            m_TextureParams: []
            m_BufferParams: []
            m_ConstantBuffers: []
            m_ConstantBufferBindings: []
            m_UAVParams: []
            m_Samplers: []
          m_SerializedKeywordStateMask: 
        progRayTracing:
          m_SubPrograms: []
          m_PlayerSubPrograms: []
          m_ParameterBlobIndices: []
          m_CommonParameters:
            m_VectorParams: []
            m_MatrixParams: []
            m_TextureParams: []
            m_BufferParams: []
            m_ConstantBuffers: []
            m_ConstantBufferBindings: []
            m_UAVParams: []
            m_Samplers: []
          m_SerializedKeywordStateMask: 
        m_HasInstancingVariant: 0
        m_HasProceduralInstancingVariant: 0
        m_UseName: 
        m_Name: 
        m_TextureName: 
        m_Tags:
          tags: {}
        m_PackageRequirements:
          m_Requirements: []
          m_StatusMessage: 
          m_CombinedStatus: 1
      m_Tags:
        tags:
          QUEUE: Transparent
          RenderPipeline: UniversalPipeline
          RenderType: Transparent
      m_LOD: 0
      m_PackageRequirements:
        m_Requirements: []
        m_StatusMessage: 
        m_CombinedStatus: 1
      m_StripFromBuild: 0
    m_KeywordNames:
    - STEREO_INSTANCING_ON
    - UNITY_SINGLE_PASS_STEREO
    - STEREO_MULTIVIEW_ON
    - STEREO_CUBEMAP_RENDER_ON
    - _SCREEN_SPACE_OCCLUSION
    - FOG_LINEAR
    - FOG_EXP
    - FOG_EXP2
    m_KeywordFlags: 0000000000000000y
    m_Name: RussoBalt/Generated/TransmissiveGlass
    m_CustomEditorName: 
    m_FallbackName: 
    m_Dependencies: []
    m_CustomEditorForRenderPipelines: []
    m_DisableNoSubshadersMessage: 1
  platforms: 
  offsets: []
  compressedLengths: []
  decompressedLengths: []
  compressedBlob: 
  stageCounts: 
  m_Dependencies: []
  m_NonModifiableTextures: {}
  m_ShaderIsBaked: 0
  m_DefaultTextures: {}
  errors: []
  m_CompileInfo:
    m_Snippets:
      26361:
        serializedVersion: 3
        m_Code: "#define KEYWORD_TYPE_FLAG_SPECIALIZED_VARIANTS (1 << 0)\n#define KEYWORD_TYPE_FLAG_RUNTIME_BRANCHING (1 << 1)\n#if defined(SHADER_STAGE_VERTEX)\n#define _SCREEN_SPACE_OCCLUSION_KEYWORD_DECLARED (1 << 0)\n#define FOG_LINEAR_KEYWORD_DECLARED (1 << 0)\n#define FOG_EXP_KEYWORD_DECLARED (1 << 0)\n#define FOG_EXP2_KEYWORD_DECLARED (1 << 0)\n#endif\n#if defined(SHADER_STAGE_FRAGMENT)\n#define _SCREEN_SPACE_OCCLUSION_KEYWORD_DECLARED (1 << 0)\n#define FOG_LINEAR_KEYWORD_DECLARED (1 << 0)\n#define FOG_EXP_KEYWORD_DECLARED (1 << 0)\n#define FOG_EXP2_KEYWORD_DECLARED (1 << 0)\n#endif\n#line 27 \"\"\n#ifdef DUMMY_PREPROCESSOR_TO_WORK_AROUND_HLSL_COMPILER_LINE_HANDLING\n#endif\n\n#define UNITY_INSTANCED_LOD_FADE\n#define UNITY_INSTANCED_SH\n#define UNITY_INSTANCED_LIGHTMAPSTS\n#define UNITY_INSTANCED_RENDERER_BOUNDS\n#line 27 \"\"\n#ifdef DUMMY_PREPROCESSOR_TO_WORK_AROUND_HLSL_COMPILER_LINE_HANDLING\n#endif\n/* UNITY: Original start of shader */\n            #pragma vertex Vert\n            #pragma fragment Frag\n            #pragma multi_compile _ _SCREEN_SPACE_OCCLUSION\n            #pragma multi_compile_fog\n            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl\"\n            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl\"\n            #include \"Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl\"\n            CBUFFER_START(UnityPerMaterial)\n                float4 _BaseMap_ST;\n                half4 _BaseColor;\n                half4 _EmissionColor;\n                float _BumpScale;\n                float _Metallic;\n                float _Roughness;\n                float _Transmission;\n                float _Thickness;\n                float _Alpha;\n            CBUFFER_END\n            TEXTURE2D(_BaseMap);\n            TEXTURE2D(_BumpMap);\n            TEXTURE2D(_TransmissionMap);\n            TEXTURE2D(_ThicknessMap);\n            TEXTURE2D(_EmissionMap);\n            SAMPLER(sampler_BaseMap);\n            SAMPLER(sampler_BumpMap);\n            SAMPLER(sampler_TransmissionMap);\n            SAMPLER(sampler_ThicknessMap);\n            SAMPLER(sampler_EmissionMap);\n            struct Attributes\n            {\n                float4 positionOS : POSITION;\n                float3 normalOS : NORMAL;\n                float4 tangentOS : TANGENT;\n                float2 uv : TEXCOORD0;\n            };\n            struct Varyings\n            {\n                float4 positionCS : SV_POSITION;\n                float2 uv : TEXCOORD0;\n                float3 positionWS : TEXCOORD1;\n                float3 normalWS : TEXCOORD2;\n                float3 tangentWS : TEXCOORD3;\n                float3 bitangentWS : TEXCOORD4;\n                float4 screenPosition : TEXCOORD5;\n            };\n            Varyings Vert(Attributes input)\n            {\n                Varyings output;\n                VertexPositionInputs positions = GetVertexPositionInputs(input.positionOS.xyz);\n                VertexNormalInputs normals = GetVertexNormalInputs(input.normalOS, input.tangentOS);\n                output.positionCS = positions.positionCS;\n                output.positionWS = positions.positionWS;\n                output.normalWS = normals.normalWS;\n                output.tangentWS = normals.tangentWS;\n                output.bitangentWS = normals.bitangentWS;\n                output.uv = TRANSFORM_TEX(input.uv, _BaseMap);\n                output.screenPosition = positions.positionNDC;\n                return output;\n            }\n            half4 Frag(Varyings input) : SV_Target\n            {\n                half4 baseColor = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv) * _BaseColor;\n                half3 normalTS = UnpackNormalScale(SAMPLE_TEXTURE2D(_BumpMap, sampler_BumpMap, input.uv), _BumpScale);\n                float3x3 tangentToWorld = float3x3(input.tangentWS.xyz, input.bitangentWS.xyz, input.normalWS.xyz);\n                half3 normalWS = normalize(TransformTangentToWorld(normalTS, tangentToWorld));\n                half transmission = SAMPLE_TEXTURE2D(_TransmissionMap, sampler_TransmissionMap, input.uv).r * _Transmission;\n                half thickness = SAMPLE_TEXTURE2D(_ThicknessMap, sampler_ThicknessMap, input.uv).r * _Thickness;\n                float2 screenUV = input.screenPosition.xy;\n                float2 offset = normalWS.xy * thickness * transmission * 0.035;\n                float blur = 0.001 + _Roughness * 0.004;\n                half3 refracted = SampleSceneColor(screenUV + offset);\n                refracted += SampleSceneColor(screenUV + offset + float2(blur, 0));\n                refracted += SampleSceneColor(screenUV + offset - float2(blur, 0));\n                refracted += SampleSceneColor(screenUV + offset + float2(0, blur));\n                refracted += SampleSceneColor(screenUV + offset - float2(0, blur));\n                refracted *= 0.2;\n                Light mainLight = GetMainLight();\n                half3 viewDirectionWS = normalize(GetWorldSpaceViewDir(input.positionWS));\n                half3 halfDirection = normalize(viewDirectionWS + mainLight.direction);\n                half diffuse = saturate(dot(normalWS, mainLight.direction));\n                half specular = pow(saturate(dot(normalWS, halfDirection)), mix(96, 8, _Roughness));\n                half3 lighting = SampleSH(normalWS) + mainLight.color * diffuse;\n                half3 color = lerp(baseColor.rgb * lighting, refracted * baseColor.rgb, transmission * 0.82);\n                color += specular * mainLight.color * mix(0.6, 0.08, _Metallic);\n                color += SAMPLE_TEXTURE2D(_EmissionMap, sampler_EmissionMap, input.uv).rgb * _EmissionColor.rgb;\n                half alpha = saturate(baseColor.a * _Alpha * (1.0 - transmission * 0.55) + 0.04);\n                return half4(color, alpha);\n            }\n            "
        m_AssetPath: 
        m_AssetName: 
        m_PlatformMask: 4294967295
        m_HardwareTierVariantsMask: 0
        m_StartLine: 29
        m_TypesMask: 3
        m_IncludesHash:
          serializedVersion: 2
          Hash: 75b96a1c7ff513f7c2c90055eddbce43
        m_CodeHash:
          serializedVersion: 2
          Hash: 00000000000000000000000000000000
        m_FromOther: 0
        m_ForceSyncCompilation: 0
        m_PerAPICompilerToolchain: 0000000000000000000000000000000000000000000000000000000000y
        m_UsedShaderApiDefinesMask: 210557440
        m_ShaderCompilationFlags: 0
        m_Language: 3
        m_VariantsUserGlobal0:
        - - _
          - _SCREEN_SPACE_OCCLUSION
        - - __
          - FOG_LINEAR
          - FOG_EXP
          - FOG_EXP2
        m_VariantsUserGlobal1:
        - - _
          - _SCREEN_SPACE_OCCLUSION
        - - __
          - FOG_LINEAR
          - FOG_EXP
          - FOG_EXP2
        m_VariantsUserGlobal2: []
        m_VariantsUserGlobal3: []
        m_VariantsUserGlobal4: []
        m_VariantsUserGlobal5: []
        m_VariantsUserGlobal6: []
        m_VariantsUserLocal0: []
        m_VariantsUserLocal1: []
        m_VariantsUserLocal2: []
        m_VariantsUserLocal3: []
        m_VariantsUserLocal4: []
        m_VariantsUserLocal5: []
        m_VariantsUserLocal6: []
        m_VariantsBuiltin0: []
        m_VariantsBuiltin1: []
        m_VariantsBuiltin2: []
        m_VariantsBuiltin3: []
        m_VariantsBuiltin4: []
        m_VariantsBuiltin5: []
        m_VariantsBuiltin6: []
        m_DynamicBranchKeywords: []
        m_PrunedKeywords0: []
        m_PrunedKeywords1: []
        m_PrunedKeywords2: []
        m_PrunedKeywords3: []
        m_PrunedKeywords4: []
        m_PrunedKeywords5: []
        m_PrunedKeywords6: []
        m_BaseRequirements: 33
        m_KeywordTargetInfo:
        - keywordName: SHADOWS_SOFT
          requirements: 227
        - keywordName: DIRLIGHTMAP_COMBINED
          requirements: 227
        - keywordName: DYNAMICLIGHTMAP_ON
          requirements: 227
        - keywordName: SHADOWS_SCREEN
          requirements: 227
        - keywordName: INSTANCING_ON
          requirements: 2048
        - keywordName: PROCEDURAL_INSTANCING_ON
          requirements: 16384
        - keywordName: STEREO_MULTIVIEW_ON
          requirements: 4075
        - keywordName: STEREO_INSTANCING_ON
          requirements: 4075
        - keywordName: UNITY_DEVICE_SUPPORTS_NATIVE_16BIT
          requirements: 536870912
        - keywordName: UNITY_DEVICE_SUPPORTS_INLINE_RAY_TRACING
          requirements: 34359738368
        m_NonStrippedUserKeywords: _SCREEN_SPACE_OCCLUSION FOG_LINEAR FOG_EXP FOG_EXP2
        m_BuiltinKeywords: 
    m_MeshComponentsFromSnippets: 0
    m_HasSurfaceShaders: 0
    m_HasFixedFunctionShaders: 0
  m_CompileSmokeTestAfterImport: 1
  m_AssetGUID: 00000000000000000000000000000000
  m_AssetLocalIdentifierInFile: 0
