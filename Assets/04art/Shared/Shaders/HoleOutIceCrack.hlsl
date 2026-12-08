// Vết nứt băng dùng chung cho vỏ băng (HoleOut/Ice) và cổng băng (HoleOut/Gate Lock Door).
// Nứt tỏa từ một điểm va chạm ở tâm vật: vài tia nứt sắc gấp khúc nhẹ, dài ngắn khác nhau, và ít nhánh rẽ phụ
// mọc thêm khi nứt nặng. Nét gọn, sáng trong, quầng mờ hẹp để mặt băng vẫn sạch.
// amount 0..1 tăng dần: vết cũ giữ nguyên chỗ, vết mới mọc thêm.
// Tọa độ p là mặt phẳng xz của vật (mặt bên dùng chung để vết nứt chạy xuyên xuống thân băng).
#ifndef HOLEOUT_ICE_CRACK_INCLUDED
#define HOLEOUT_ICE_CRACK_INCLUDED

#define ICE_CRACK_TAU 6.2831853

struct IceCrackResult
{
    float core;   // đường nứt sắc, sáng trắng
    float shadow; // bóng tối mảnh lệch bên cạnh đường nứt (độ sâu của khe nứt)
    float halo;   // quầng trắng sữa mềm quanh vết nứt (mặt phẳng nứt bên trong khối băng)
    float facet;  // -1..1: mỗi mảnh vỡ bắt sáng hơi khác nhau
};

// Băm không dùng sin để ổn định trên GPU di động.
float IceCrackHash(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float IceCrackNoise(float2 p)
{
    float2 i = floor(p), f = frac(p);
    f = f * f * (3.0 - 2.0 * f);
    return lerp(lerp(IceCrackHash(i), IceCrackHash(i + float2(1, 0)), f.x),
        lerp(IceCrackHash(i + float2(0, 1)), IceCrackHash(i + 1.0), f.x), f.y);
}

// Lệch gấp khúc: nhiễu giá trị hai tầng cho đường nứt răng cưa nhưng không rung lắc.
float IceCrackJag(float x, float seed)
{
    return (IceCrackNoise(float2(x * 2.6, seed)) - 0.5) * 0.85
         + (IceCrackNoise(float2(x * 7.3, seed + 7.3)) - 0.5) * 0.15;
}

// Một họ tia nứt: count tia chia đều vòng tròn, lệch ngẫu nhiên. Trả về khoảng cách (đơn vị vật) tới tia gần nhất
// còn trong độ dài của nó, và chỉ số tia.
float IceCrackSpokes(float r, float a, float count, float seed, float startR, float reach, float amount, float jag, out float id)
{
    float t = a * count / ICE_CRACK_TAU;
    id = floor(t + 0.5);
    id = id >= count ? id - count : id; // tia ở mép nối góc 0/360 độ là một tia
    float h = IceCrackHash(float2(id, seed));
    // Tia xuất hiện dần: tia có hash nhỏ hiện trước, vết cũ giữ nguyên.
    float appear = saturate((amount * 1.35 - h) * 4.0);
    float len = reach * (0.45 + 0.55 * IceCrackHash(float2(id, seed + 3.1))) * saturate(amount * 1.6 + 0.15);
    float local = t - floor(t + 0.5) - (IceCrackHash(float2(id, seed + 1.7)) - 0.5) * 0.55;
    local -= IceCrackJag(r / max(reach, 0.01) * 2.0, id * 1.31 + seed) * jag / max(r * 2.2 + 0.25, 0.25);
    float dist = abs(local) * ICE_CRACK_TAU / count * r;
    // Thon dần về cuối tia; ngoài khoảng [startR, len] coi như không có.
    float inside = step(startR, r) * step(r, len) * step(0.001, appear);
    float taper = saturate(1.0 - (r - startR) / max(len - startR, 0.01));
    float thickness = 0.55 + 0.75 * IceCrackHash(float2(id, seed + 5.9)); // mỗi tia dày mỏng khác nhau
    return inside > 0.5 ? dist / max(sqrt(taper) * appear * thickness, 0.06) : 1e3;
}

// Tọa độ nứt: mặt trên giữ nguyên xz; mặt bên được "mở" ra ngoài theo độ sâu dưới đỉnh,
// nên tia nứt chạm mép trên chạy tiếp xuống thân khối thay vì thành sọc thẳng đứng.
float2 IceCrackPlane(float3 positionOS, float3 normalOS, float top)
{
    float2 n = normalOS.xz;
    float len = length(n);
    float2 outward = len > 0.01 ? n / len : float2(0.0, 0.0);
    return positionOS.xz + outward * max(top - positionOS.y, 0.0);
}

IceCrackResult IceCrack(float2 p, float amount, float reach, float width)
{
    IceCrackResult o;
    o.core = 0; o.shadow = 0; o.halo = 0; o.facet = 0;
    if (amount <= 0.001) return o;

    float r = length(p);
    float a = atan2(p.y, p.x) + ICE_CRACK_TAU * 0.5;

    // Vài tia chính sắc và ít nhánh phụ bắt đầu xa tâm, chỉ hiện khi nứt nặng.
    float idMain, idBranch;
    float dMain = IceCrackSpokes(r, a, 5.0, 11.0, 0.0, reach, amount, 0.2, idMain);
    float dBranch = IceCrackSpokes(r, a + 0.53, 7.0, 29.0, reach * 0.3, reach * 0.7, saturate(amount - 0.35) * 1.6, 0.25, idBranch);
    dBranch *= 1.5; // nhánh mảnh hơn

    float d = min(dMain, dBranch);
    float aa = max(fwidth(r) * 0.75, 1e-4);
    o.core = 1.0 - smoothstep(width * 0.5, width * 0.5 + aa, d);
    // Khe nứt có chiều sâu: bóng mảnh ngay cạnh lõi sáng.
    o.shadow = (1.0 - smoothstep(width * 0.55, width * 1.4 + aa, d)) * (1.0 - o.core);
    o.halo = exp(-d / max(width * 2.0, 1e-4)) * saturate(amount * 1.5) * 0.6;

    // Điểm va chạm nhỏ tại tâm.
    float crush = 1.0 - smoothstep(0.0, reach * 0.05 * saturate(amount * 2.0), r);
    o.core = max(o.core, crush * 0.7);
    o.halo = max(o.halo, crush * 0.6);
    return o;
}

#endif
