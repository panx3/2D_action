Shader "IronBallGirl/Clock Gear Recess"
{
    Properties
    {
        [PerRendererData] _MainTex ("Loose gear silhouette", 2D) = "white" {}
        _MotorOffset ("Motor relative to socket", Vector) = (-1.46,-2.27,0,0)
        _Lip ("Floor surface above axle", Float) = 0.9
    }
    SubShader
    {
        Tags { "Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="False" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma target 3.0
            #include "UnityCG.cginc"

            sampler2D _MainTex;
            float4 _MotorOffset;
            float _Lip;
            struct output { float4 pos:SV_POSITION; float2 uv:TEXCOORD0; };
            output vert(appdata_base v)
            {
                output o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.texcoord.xy;
                return o;
            }

            static const float3 ink = float3(.045,.035,.08);
            static const float3 dark = float3(.05,.11,.15);
            static const float3 enamel = float3(.115,.34,.34);
            static const float3 patina = float3(.34,.57,.51);
            static const float3 umber = float3(.30,.14,.12);
            static const float3 gold = float3(.76,.42,.19);
            static const float3 glint = float3(1,.77,.43);

            // Positive distances are inside the chamfered casting.
            float panel(float2 p, float2 size, float corner)
            {
                float2 q = size - abs(p);
                return min(min(q.x,q.y), (q.x+q.y-corner)*.7071);
            }

            float3 brass(float t)
            {
                return t < -.65 ? umber : t < -.21 ? float3(.53,.25,.13) :
                       t < .27 ? gold : t < .57 ? glint : t < .84 ? gold : umber;
            }

            float3 stud(float3 base, float2 p)
            {
                float d = dot(p,p);
                if (d > 16) return base;
                if (d > 9) return ink;
                return p.y > 1 ? glint : p.y > -1 ? gold : umber;
            }

            float relief(float2 p)
            {
                float3 q = frac(p.xyx * float3(.1031,.11369,.13787));
                q += dot(q, q.yzx + 19.19);
                return frac((q.x + q.y) * q.z);
            }

            // A sleeved copper elbow meets the clock's existing vertical power conduit.
            float3 coupling(float2 p)
            {
                // The union nut overlaps the cap of the vertical line, including when it lights up.
                float2 nut = p - float2(101,-30);
                if (panel(nut,float2(8,11),3) >= 0)
                {
                    float rim = panel(nut,float2(8,11),3);
                    if (rim < 1) return ink;
                    if (rim < 3) return brass(nut.x/8)*.80;
                    if (length(nut) < 4) return stud(ink,nut);
                    return enamel * (.9 + nut.x*.055);
                }
                float2 q = p - float2(90,-35);
                float u = q.x < 0 ? q.y-11 : q.y < 0 ? q.x-11 : length(q)-11;
                float sleeve = min(abs(p.x-68),abs(p.x-83));
                bool joint = (sleeve < 4 && p.x < 90) || p.y < -34;
                float width = joint ? 9 : 6;
                clip(min(min(width-abs(u),p.y+41),p.x-50));
                float3 c = brass(u/width) * float3(.92,.81,.78);
                if (joint) c = lerp(dark,patina,saturate(.47 + u/width*.57));
                if (abs(u) > width-1 || (sleeve > 3 && sleeve < 4) ||
                    (p.y < -34 && p.y > -36) || p.y < -40) c = ink;
                if (sleeve > 1 && sleeve < 3) c = brass(u/width)*.87;
                return c;
            }

            fixed4 frag(output i):SV_Target
            {
                // One dot = 1/32 world unit. The carrier spans 8 x 6.25 units, centred between axles in Y.
                float2 p = floor((i.uv-.5)*float2(256,200) + float2(0,_MotorOffset.y*16)) + .5;
                float2 m = p - _MotorOffset.xy*32;
                float lip = floor(_Lip*32);
                float deck = panel(p-float2(-2,lip-46),float2(64,46),10);
                float caseDepth = panel(m,float2(62,61),16);
                float shell = max(deck,caseDepth);
                float3 col = ink;
                // Step the lower edge forward a few pixels to reveal the thickness of the casting.
                if (shell < 0)
                {
                    float2 stepBack = float2(-2,4);
                    float side = max(panel(p+stepBack-float2(-2,lip-46),float2(64,46),10),
                                     panel(m+stepBack,float2(62,61),16));
                    if (side > 0) col = side < 1.5 ? ink : dark;
                    else col = coupling(p);
                }
                else
                {
                    float r = length(p), d = length(m);
                    float grain = relief(floor(p*.5));
                    float light = saturate(.52 + p.y*.003 + p.x*.0015);
                    col = enamel * (.70 + .49*light + .11*grain);
                    // Recessed panel line, bronze piping and a dark cast sidewall.
                    if (shell < 8) col = dark;
                    if (shell < 6) col = brass((shell-4)*.48) * (.67 + .27*light);
                    if (shell < 2) col = ink;
                    if (shell > 8 && shell < 10) col = patina*.69;
                    if (shell > 10 && grain < .095) col *= .74;

                    // A narrow upper surface and front rail continue the lip of the adjacent tiles.
                    float top = lip-p.y;
                    if (top < 20 && shell > 1)
                    {
                        col = top < 2 ? patina : top < 9 ? enamel*1.18 :
                              top < 11 ? dark : top < 17 ? brass((14-top)/3) : ink;
                        if (abs(p.x) > 52 && abs(p.x) < 56) col *= .46;
                    }
                    // Panel joint at the base of the saddle.
                    if (abs(p.y+58) < 1.5 && p.x > 6 && p.x < 49) col = dark;
                    if (abs(p.y+56) < .65 && p.x > 6 && p.x < 49) col = patina*.73;

                    float2 key = float2(.45,.89);
                    float bearing = dot(m/max(d,1),key);
                    if (d < 56) col = ink;
                    if (d < 54) col = lerp(umber,gold,saturate(.55 + .52*bearing));
                    if (d < 51) col = dark;
                    if (d < 49) col = ink * (1.05 + .45*bearing);

                    // The upper socket is an open, machined saddle, with the loose gear as a faint keying guide.
                    float bore = length(float2(p.x,min(p.y,0)));
                    float lightAngle = dot(p/max(r,1),key);
                    if (bore < 53 && d > 50)
                    {
                        col = ink;
                        if (bore < 51) col = lerp(umber,gold,saturate(.42-.56*lightAngle));
                        if (bore < 48) col = dark;
                        if (bore < 46) col = ink;
                    }
                    if (bore < 44)
                    {
                        float guide = step(.5,tex2D(_MainTex,saturate(p/85+.5)).a);
                        float3 back = lerp(float3(.25,.155,.145),float3(.09,.065,.11),saturate(r/48));
                        col = lerp(float3(.25,.17,.165),back*.80,guide);
                        if (r < 31 && r > 29) col = float3(.31,.19,.15);
                        if (r < 28 && r > 27) col = ink;
                        // Shadowed interior of the horizontal slot, at the same depth as the walkway.
                        if (p.y > 12) col *= .74;
                        if (p.y > 16) col = p.y > 23 ? enamel*.82 : dark;
                        if (p.y > 18 && p.y < 22 && frac((p.x+4)/8) < .64) col = ink;
                        if (p.y > 15 && p.y < 17) col = umber;
                        if (p.y > 25) col = p.y > 26 ? gold*.87 : umber;
                        if (p.y > 27) col = ink;
                        if (r < 16) col = ink;
                        if (r < 14) col = enamel*.72;
                        if (r < 11) col = lerp(umber,glint,saturate(.4+.8*lightAngle));
                        if (r < 8) col = ink;
                        if (r < 6 && p.y < -2) col = umber;
                    }
                    // Cut windows where the two gears mesh. Keep the motor clear of the top flange.
                    if (d < 49 && r > 41) col = ink;
                    if (bore > 43 && bore < 52 && d > 51 && p.y < 12)
                    {
                        float phase = frac(atan2(p.y,p.x)*(14/6.2831853)+.5);
                        if (abs(phase-.5)<.165 && bore < 48)
                            col = bore < 45 ? gold*.87 : umber;
                    }
                    if (abs(p.x) > 43 && abs(p.x) < 52 && p.y > 8)
                    {
                        float rail = abs(p.x)-43;
                        col = rail < 1 || rail > 8 ? ink : rail < 3 ? gold : umber;
                        if (p.y > 24 || abs(p.y-12)<1) col = brass((rail-4)/4);
                    }
                    col = stud(col,float2(abs(p.x+2)-55,p.y-19));
                    col = stud(col,float2(abs(m.x)-46,m.y+47));
                    col = stud(col,m-float2(-47,46));
                    col = stud(col,p-float2(46,-47));
                    float lens = length(p-float2(55,10));
                    if (lens < 5) col = ink;
                    if (lens < 3) col = umber;
                    if (shell > 2) col *= .96+.08*grain;
                }
                col = floor(col*48+.5)/48;
                #ifndef UNITY_COLORSPACE_GAMMA
                col = GammaToLinearSpace(col);
                #endif
                return fixed4(col,1);
            }
            ENDCG
        }
    }
}
