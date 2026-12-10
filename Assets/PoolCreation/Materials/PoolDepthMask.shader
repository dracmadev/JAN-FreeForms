// Shader de máscara de profundidad: no pinta nada (ColorMask 0) pero SÍ escribe profundidad,
// de modo que todo lo que se dibuje después por detrás de esta geometría queda oculto.
// Se dibuja antes que el resto de objetos opacos y transparentes (Queue Geometry-10).
// Escrito en CG sin LightMode para que funcione igual en el pipeline Built-in y en URP
// (URP dibuja los passes sin LightMode como "SRPDefaultUnlit").
Shader "PoolCreator/DepthMask"
{
    SubShader
    {
        Tags { "Queue" = "Geometry-10" "RenderType" = "Opaque" }

        Pass
        {
            ColorMask 0
            ZWrite On
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            struct appdata { float4 vertex : POSITION; };
            struct v2f { float4 pos : SV_POSITION; };

            v2f vert(appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                return o;
            }

            fixed4 frag(v2f i) : SV_Target { return 0; }
            ENDCG
        }
    }
    Fallback Off
}
