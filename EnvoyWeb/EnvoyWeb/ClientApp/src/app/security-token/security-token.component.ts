import { Component, OnInit } from '@angular/core';
import { ActivatedRoute } from '@angular/router';
import { LiveDataService} from '../live-data-service/live-data-service';

@Component({
  selector: 'app-security-token',
  template: ''
})
export class SecurityTokenComponent implements OnInit {

  constructor(private liveDataService: LiveDataService, private route: ActivatedRoute) { }

  ngOnInit(): void {
    const code = this.route.snapshot.queryParamMap.get('code');
    console.log('Code=' + code);
    let data = {
      code: code,
      redirect_uri: window.location.origin + window.location.pathname,
      timestamp: new Date().toISOString()
    };
    this.liveDataService.SecurityCode(data);    
    window.close();
  }
}
