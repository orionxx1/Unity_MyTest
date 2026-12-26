#ifndef REALISTIC_WATER_WAVE_INCLUDE
#define REALISTIC_WATER_WAVE_INCLUDE

uint _WaveCount;
half _MaxWaveHeight;
half4 waveData[8]; //xy dir, z steepness, w wavelength

struct GerstnerWaveResult
{
	half3 offsetWS;
	half3 tangentWS;
	half3 bitangentWS;
	half3 normalWS;
};

//https://catlikecoding.com/unity/tutorials/flow/waves/
void GerstnerWave(half4 wave, float3 p, half mask, inout GerstnerWaveResult result) 
{
	half steepness = wave.z * mask;
	half wavelength = wave.w;
	half k = TWO_PI / wavelength;
	half c = sqrt(9.8 / k);
	half2 d = normalize(wave.xy);
	half f = k * (dot(d, p.xz) - c * _Time.y);
	half a = steepness / k;
				
	result.tangentWS += float3(
		-d.x * d.x * (steepness * sin(f)),
		d.x * (steepness * cos(f)),
		-d.x * d.y * (steepness * sin(f))
	);

	result.bitangentWS += float3(
		-d.x * d.y * (steepness * sin(f)),
		d.y * (steepness * cos(f)),
		-d.y * d.y * (steepness * sin(f))
	);

	result.offsetWS += float3(
		d.x * (a * cos(f)),
		a * sin(f),
		d.y * (a * cos(f))
	);
}

GerstnerWaveResult SampleWaves(float3 positionWS, half mask)
{
	GerstnerWaveResult wave;
	wave.offsetWS = 0;
	wave.tangentWS = half3(1.0, 0.0, 0.0);
	wave.bitangentWS = half3(0.0, 0.0, 1.0);
	wave.normalWS = half3(0.0, 1.0, 0.0);

	UNITY_LOOP
	for(uint i = 0; i < _WaveCount; i++)
	{
		GerstnerWave(waveData[i], positionWS, mask, wave);
	}
	wave.tangentWS = normalize(wave.tangentWS);
	wave.bitangentWS = normalize(wave.bitangentWS);
	wave.normalWS = normalize(cross(wave.bitangentWS, wave.tangentWS));
	return wave;
}

#endif