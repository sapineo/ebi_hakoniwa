using System;
using EbiHakoniwa.Simulation;
using UnityEngine;

namespace EbiHakoniwa.Presentation
{
    public sealed class VillageAudio : MonoBehaviour
    {
        const int Rate = 22050;
        const string Prefix = "Village.Audio.";
        private AudioSource _music, _effects, _ambience;
        readonly AudioClip[] _tracks=new AudioClip[5];
        readonly bool[] _generated=new bool[5];
        static VillageAudio _current;
        public bool DeliverySound { get; private set; }
        internal bool Playing => _music.isPlaying && _music.volume>0;
        public static void Menu(bool opening) => _current?.Play(opening?7:8);
        public static void Click() => _current?.Play(0);
        void Completed() => Play(1);
        void Departed() => Play(9);
        void Care() => Play(10);
        private readonly AudioClip[] _clips = new AudioClip[11];
        private SimulationEngine _sim;
        private TaskbarOverlayController _dock;
        private int _born, _trips, _canals, _skills;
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

        public static float[] Score(bool night=false)
        {
            var samples = new float[Rate*32];
            int[] bass = {48,45,41,43,48,45,41,43};
            int[] melody = {72,76,79,0,76,74,72,0,69,72,76,0,79,76,0,72,
                69,72,74,0,76,72,69,0,67,71,74,0,79,0,74,0,
                76,79,84,0,83,79,76,0,72,76,81,0,79,76,0,72,
                69,72,77,0,76,0,72,69,71,74,79,0,74,0,0,0};
            if(night)
            {
                bass=new[]{45,41,48,43,45,41,43,45};
                melody=new[]{69,0,72,0,76,0,0,0,77,0,76,0,72,0,0,0,67,0,72,0,76,0,79,0,74,0,71,0,67,0,0,0,
                    69,0,72,0,76,0,81,0,77,0,72,0,69,0,0,0,67,0,71,0,74,0,0,0,72,0,69,0,0,0,0,0};
            }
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

        static float[] Ambient(int mode)
        {
            var samples=new float[Rate*8];
            var random=new System.Random(mode);
            double breeze=0;
            for(int i=0;i<samples.Length;i++)
            {
                double noise=random.NextDouble()*2-1;
                breeze+=.035*(noise-breeze);
                double wind=.65+.3*Math.Sin(i*Math.PI*2/samples.Length);
                samples[i]=(float)((mode==4?.035*noise:.32*breeze)*wind*Math.Min(1,Math.Min(i,samples.Length-i)/500.0));
            }
            if(mode==2)
                for(int i=0;i<44;i++) Note(samples,random.NextDouble()*7.8,random.Next(72,88),.16,.018);
            return samples;
        }

        void SetTrack(AudioSource source,int index)
        {
            if (source.clip==_tracks[index]) return;
            source.clip=_tracks[index];
            source.loop=true;
            source.Play();
        }

        void Landscape()
        {
            SetTrack(_music,_sim.IsNight?1:0);
            SetTrack(_ambience,_sim.CurrentWeather switch { WeatherKind.LightRain=>4,WeatherKind.Breeze=>3,_=>2 });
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
            _sim=sim; _dock=dock; _preview=preview && Array.IndexOf(Environment.GetCommandLineArgs(),"-audioBench")<0;
            _music=Source(); _effects=Source(); _ambience=Source();
            int Read(string key,int fallback) => preview ? fallback : PlayerPrefs.GetInt(Prefix+key,fallback);
            Master=Mathf.Clamp(Read("Master",40),0,100);
            Music=Mathf.Clamp(Read("Music",40),0,100);
            Effects=Mathf.Clamp(Read("Effects",60),0,100);
            DeliverySound=Read("Delivery",0)!=0;
            MuteDock=Read("Dock",1)!=0;
            Apply(dock.IsTaskbarMode);
            if (_preview) return;
            if (preview) DeliverySound=true;
            _current=this;
            string[] names={"Day","Night","Stream","Wind","Rain"};
            for(int i=0;i<names.Length;i++)
            {
                _tracks[i]=Resources.Load<AudioClip>("Audio/"+names[i]);
                if (_tracks[i]!=null) continue;
                _generated[i]=true;
                _tracks[i]=Clip(names[i],i<2?Score(i==1):Ambient(i));
            }
            Landscape();
            sim.BuildingCompleted+=Completed;
            sim.ResidentCaredFor+=Care;
            sim.Expeditions.Departed+=Departed;
            int[][] tones = {new[]{74},new[]{55,62},new[]{74,81},new[]{76,79,84},new[]{67,72,76},new[]{48},new[]{72,79,76},new[]{67,72},new[]{72,67},new[]{60,67,74},new[]{76,81}};
            for(int k=0;k<tones.Length;k++)
            {
                var samples=new float[Rate/2];
                for(int i=0;i<tones[k].Length;i++) Note(samples,.075*i,tones[k][i],k==5?.13:.28,.30);
                _clips[k]=Clip("Village "+k,samples);
            }
            _dock.OnTaskbarModeChanged+=Apply;
            _sim.Delivered+=Parcel;
            Observe(false);
        }

        private void Apply(bool dock)
        {
            bool mute=_preview || (dock && MuteDock);
            _music.volume=mute ? 0 : Master*Music*.0001f;
            _ambience.volume=_music.volume*.5f;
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
            if(row==4) DeliverySound=!DeliverySound;
            Apply(_dock.IsTaskbarMode);
            if (_preview) return;
            PlayerPrefs.SetInt(Prefix+"Master",Master);
            PlayerPrefs.SetInt(Prefix+"Music",Music);
            PlayerPrefs.SetInt(Prefix+"Effects",Effects);
            PlayerPrefs.SetInt(Prefix+"Dock",MuteDock?1:0);
            PlayerPrefs.SetInt(Prefix+"Delivery",DeliverySound?1:0);
            PlayerPrefs.Save();
        }

        private void Play(int id)
        {
            if (!_sim.IsOfflineProgressRunning && _effects.volume>0 && _clips[id]!=null) _effects.PlayOneShot(_clips[id], id==5?.20f:id==0?.24f:.8f);
        }

        private void Parcel(SimulationEngine.Shipment item)
        {
            if (!DeliverySound || _sim.IsOfflineProgressRunning || Time.unscaledTime<_nextParcel) return;
            _nextParcel=Time.unscaledTime+15;
            Play(5);
        }

        private void LateUpdate()
        {
            if (!_preview && _sim!=null) { Landscape(); Observe(!_sim.IsOfflineProgressRunning); }
        }

        private void Observe(bool notify)
        {
            if (notify)
            {
                if (_sim.Factory.TotalProducedCount>_born) Play(3);
                else if (_sim.Expeditions.CompletedExpeditionsCount>_trips) Play(6);
                else if (_sim.Upgrades.UnlockedIds.Count>_skills) Play(4);
                else if (_sim.WaterwayVersion>_canals) Play(2);
            }
            _born=_sim.Factory.TotalProducedCount;
            _trips=_sim.Expeditions.CompletedExpeditionsCount;
            _skills=_sim.Upgrades.UnlockedIds.Count;
            _canals=_sim.WaterwayVersion;
        }

        private void OnDestroy()
        {
            if (_dock!=null) _dock.OnTaskbarModeChanged-=Apply;
            if (_sim!=null) _sim.Delivered-=Parcel;
            if (_current==this) _current=null;
            if (_sim!=null)
            {
                _sim.BuildingCompleted-=Completed;
                _sim.ResidentCaredFor-=Care;
                _sim.Expeditions.Departed-=Departed;
            }
            for(int i=0;i<_tracks.Length;i++) if(_generated[i]) Destroy(_tracks[i]);
            foreach (var clip in _clips) if(clip!=null) Destroy(clip);
        }
    }
}
