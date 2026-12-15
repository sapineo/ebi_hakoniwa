using System;
using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    public sealed class VillageAudio : MonoBehaviour
    {
        const int Rate = 22050;
        const string Prefix = "Village.Audio.";
        private AudioSource _music, _effects;
        private readonly AudioClip[] _clips = new AudioClip[7];
        private SimulationEngine _sim;
        private TaskbarOverlayController _dock;
        private int _born, _trips, _buildings, _canals, _skills;
        private float _nextParcel;
        private bool _preview;
        public int Master { get; private set; }
        public int Music { get; private set; }
        public int Effects { get; private set; }
        public bool MuteDock { get; private set; }

        private AudioSource Source()
        {
            var source = gameObject.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0;
            return source;
        }

        public static float[] Score()
        {
            var samples = new float[Rate*32];
            int[] bass = {48,45,41,43,48,45,41,43};
            int[] melody = {72,76,79,0,76,74,72,0,69,72,76,0,79,76,0,72,
                69,72,74,0,76,72,69,0,67,71,74,0,79,0,74,0,
                76,79,84,0,83,79,76,0,72,76,81,0,79,76,0,72,
                69,72,77,0,76,0,72,69,71,74,79,0,74,0,0,0};
            for (int i=0;i<bass.Length;i++)
            {
                Note(samples,i*4,bass[i],3.6,.17);
                Note(samples,i*4+1,bass[i]+7,2.4,.09);
                Note(samples,i*4+2,bass[i]+12,1.9,.08);
            }
            for (int i=0;i<melody.Length;i++)
                if (melody[i]>0) Note(samples,i*.5,melody[i],1.45,i%2==0?.15:.09);
            return samples;
        }

        private static void Note(float[] data,double start,int midi,double seconds,double gain)
        {
            double omega = 2*Math.PI*440*Math.Pow(2,(midi-69)/12.0)/Rate;
            int offset=(int)(start*Rate);
            int length=Math.Min(data.Length-offset,(int)(seconds*Rate));
            for (int i=0;i<length;i++)
            {
                double envelope = Math.Min(1,i/270.0)*Math.Min(1,(length-i)/450.0)*Math.Exp(-4.5*i/length);
                data[offset+i]+=(float)(gain*envelope*(Math.Sin(i*omega)+.14*Math.Sin(i*omega*2)));
            }
        }

        private static AudioClip Clip(string label,float[] samples)
        {
            var clip=AudioClip.Create(label,samples.Length,1,Rate,false);
            clip.SetData(samples,0);
            return clip;
        }

        internal void Initialize(SimulationEngine sim,TaskbarOverlayController dock,bool preview)
        {
            _sim=sim; _dock=dock; _preview=preview;
            _music=Source(); _effects=Source();
            int Read(string key,int fallback) => preview ? fallback : PlayerPrefs.GetInt(Prefix+key,fallback);
            Master=Mathf.Clamp(Read("Master",40),0,100);
            Music=Mathf.Clamp(Read("Music",40),0,100);
            Effects=Mathf.Clamp(Read("Effects",60),0,100);
            MuteDock=Read("Dock",1)!=0;
            Apply(dock.IsTaskbarMode);
            if (preview) return;
            _music.clip=Clip("Canal at dawn",Score());
            _music.loop=true;
            int[][] tones = {new[]{74},new[]{55,62},new[]{74,81},new[]{76,79,84},new[]{67,72,76},new[]{48},new[]{72,79,76}};
            for(int k=0;k<tones.Length;k++)
            {
                var samples=new float[Rate/2];
                for(int i=0;i<tones[k].Length;i++) Note(samples,.075*i,tones[k][i],k==5?.13:.28,.30);
                _clips[k]=Clip("Village "+k,samples);
            }
            _music.Play();
            _dock.OnTaskbarModeChanged+=Apply;
            _sim.Delivered+=Parcel;
            Observe(false);
        }

        private void Apply(bool dock)
        {
            bool mute=_preview || (dock && MuteDock);
            _music.volume=mute ? 0 : Master*Music*.0001f;
            _effects.volume=mute ? 0 : Master*Effects*.0001f;
            if (mute) _effects.Stop();
        }

        internal void Adjust(int row,int amount)
        {
            int Change(int value)=>Mathf.Clamp(value+amount,0,100);
            if(row==0) Master=Change(Master);
            if(row==1) Music=Change(Music);
            if(row==2) Effects=Change(Effects);
            if(row==3) MuteDock=!MuteDock;
            Apply(_dock.IsTaskbarMode);
            if (_preview) return;
            PlayerPrefs.SetInt(Prefix+"Master",Master);
            PlayerPrefs.SetInt(Prefix+"Music",Music);
            PlayerPrefs.SetInt(Prefix+"Effects",Effects);
            PlayerPrefs.SetInt(Prefix+"Dock",MuteDock?1:0);
            Play(0);
        }

        private void Play(int id)
        {
            if (_effects.volume>0 && _clips[id]!=null) _effects.PlayOneShot(_clips[id], id==5?.32f:1);
        }

        private void Parcel(SimulationEngine.Shipment item)
        {
            if (_sim.IsOfflineProgressRunning || Time.unscaledTime<_nextParcel) return;
            _nextParcel=Time.unscaledTime+2;
            Play(5);
        }

        private void LateUpdate()
        {
            if (!_preview && _sim!=null) Observe(!_sim.IsOfflineProgressRunning);
        }

        private void Observe(bool notify)
        {
            if (notify)
            {
                if (_sim.Factory.TotalProducedCount>_born) Play(3);
                else if (_sim.Expeditions.CompletedExpeditionsCount>_trips) Play(6);
                else if (_sim.Upgrades.UnlockedIds.Count>_skills) Play(4);
                else if (_sim.Buildings.Count>_buildings) Play(1);
                else if (_sim.WaterwayVersion>_canals) Play(2);
            }
            _born=_sim.Factory.TotalProducedCount;
            _trips=_sim.Expeditions.CompletedExpeditionsCount;
            _skills=_sim.Upgrades.UnlockedIds.Count;
            _buildings=_sim.Buildings.Count;
            _canals=_sim.WaterwayVersion;
        }

        private void OnDestroy()
        {
            if (_dock!=null) _dock.OnTaskbarModeChanged-=Apply;
            if (_sim!=null) _sim.Delivered-=Parcel;
            if (_music!=null && _music.clip!=null) Destroy(_music.clip);
            foreach (var clip in _clips) if(clip!=null) Destroy(clip);
        }
    }
}
